using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEngine;

namespace VRChatToSbox
{
    /// <summary>
    /// Writes an avatar as one binary bundle: what a game builds the avatar from in memory, without the engine's compiler
    /// and without a file per mesh, material and texture. An avatar server stores and hands out bundles.
    ///
    /// A bundle carries no name of the Unity project: bones, blend shapes, meshes, materials and textures are numbers.
    /// The format is described in Documentation~/bundle-format.md; the game's reader is Sbox/Code/Avatar/VrcAvatarBundle.cs.
    /// </summary>
    internal static class BundleWriter
    {
        public const int Version = 1;

        /// <summary>A model built in memory skins a vertex to one of its first 256 bones only.</summary>
        public const int MaxPaletteBones = 256;

        // The engine keeps a mesh's blend shapes in one texture: 512 vertices a row, two rows a blend shape
        private const int MorphAtlasRows = 32000;
        private const int MorphAtlasWidth = 512;

        private static readonly byte[] Magic = Encoding.ASCII.GetBytes( "VRBXAVTR" );

        /// <summary>A piece of the avatar drawn with one material, skinned to at most 256 bones.</summary>
        private sealed class Part
        {
            public int Material;
            public readonly List<int> Palette = new List<int>();
            public readonly Dictionary<int, int> PaletteIndex = new Dictionary<int, int>();
            public readonly List<Vector3> Positions = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Vector4> Tangents = new List<Vector4>();
            public readonly List<Vector2> Uvs = new List<Vector2>();
            public readonly List<byte> BoneIndices = new List<byte>();
            public readonly List<byte> BoneWeights = new List<byte>();
            public readonly List<int> Indices = new List<int>();
            public readonly SortedDictionary<int, MorphDeltas> Morphs = new SortedDictionary<int, MorphDeltas>();
            public readonly HashSet<int> MorphIds = new HashSet<int>();
            public bool Closed;

            public int VertexCount => Positions.Count;
        }

        private sealed class MorphDeltas
        {
            public readonly List<int> Vertices = new List<int>();
            public readonly List<Vector3> Positions = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
        }

        /// <param name="materials">The converted material of each Unity material the model uses.</param>
        /// <param name="infoJson">The avatar's description, with bones and blend shapes named by their numbers.</param>
        public static byte[] Build( ModelData model, IDictionary<Material, Vmat> materials, IList<BundledTexture> textures, string infoJson, ExportReport report )
        {
            // The sections are held in memory, each under two gigabytes
            if ( textures.Sum( t => (long)t.Data.Length ) > 1500L * 1024 * 1024 )
            {
                report.Error( "The avatar's textures are too large for one bundle: lower the largest texture size." );
                return null;
            }

            var materialOrder = new List<Material>();
            var parts = BuildParts( model, materialOrder );

            var sections = new List<KeyValuePair<string, byte[]>>
            {
                new KeyValuePair<string, byte[]>( "INFO", Encoding.UTF8.GetBytes( infoJson ) ),
                new KeyValuePair<string, byte[]>( "SKEL", Skeleton( model ) ),
                new KeyValuePair<string, byte[]>( "MATS", Materials( materialOrder.Select( m => materials[m] ).ToList(), textures.Count ) ),
                new KeyValuePair<string, byte[]>( "GEOM", Geometry( parts ) ),
                new KeyValuePair<string, byte[]>( "TEXS", Textures( textures ) ),
            };

            report.Info( $"Bundle: {parts.Count} parts, {parts.Sum( p => p.VertexCount )} vertices, {materialOrder.Count} materials, {textures.Count} textures " +
                $"({textures.Sum( t => (long)t.Data.Length ) / ( 1024 * 1024 )} MB before compression)." );

            return Container( sections );
        }

        // ------------------------------------------------------------------------------------------------------------
        // Parts

        private static int VertexBudget( int morphCount )
        {
            if ( morphCount <= 0 ) return int.MaxValue;
            return Math.Max( 1, MorphAtlasRows / ( 2 * morphCount ) ) * MorphAtlasWidth;
        }

        private static List<Part> BuildParts( ModelData model, List<Material> materialOrder )
        {
            var parts = new List<Part>();
            var open = new Dictionary<Material, Part>();

            foreach ( var mesh in model.Meshes )
            {
                var influences = mesh.Influences;
                var morphIds = mesh.Morphs.Select( m => model.MorphId( m.SourceName ) ).ToArray();

                foreach ( var subMesh in mesh.SubMeshes )
                {
                    if ( !materialOrder.Contains( subMesh.Material ) ) materialOrder.Add( subMesh.Material );
                    var material = materialOrder.IndexOf( subMesh.Material );

                    // The part this material's last sub mesh went to takes this one too, while its blend shapes still fit
                    open.TryGetValue( subMesh.Material, out var part );
                    if ( part != null )
                    {
                        var union = new HashSet<int>( part.MorphIds );
                        union.UnionWith( morphIds );
                        var used = new HashSet<int>( subMesh.Triangles ).Count;
                        if ( part.VertexCount + used > VertexBudget( union.Count ) ) part = null;
                    }

                    // Segments: a sub mesh is cut where its part is full, and a vertex has a number in each part it is in
                    var segments = new List<KeyValuePair<Part, Dictionary<int, int>>>();
                    Dictionary<int, int> map = null;
                    var triangles = subMesh.Triangles;
                    var corner = new int[3];
                    var newBones = new List<int>();

                    for ( var t = 0; t + 2 < triangles.Length; t += 3 )
                    {
                        // Unity's triangles wind the other way round once the space is mirrored
                        corner[0] = triangles[t];
                        corner[1] = triangles[t + 2];
                        corner[2] = triangles[t + 1];

                        var fits = part != null && !part.Closed;
                        if ( fits )
                        {
                            newBones.Clear();
                            var newVertices = 0;
                            foreach ( var v in corner )
                            {
                                if ( map != null && map.ContainsKey( v ) ) continue;
                                newVertices++;
                                for ( var s = 0; s < influences; s++ )
                                {
                                    if ( mesh.BoneWeights[v * influences + s] <= 0f ) continue;
                                    var bone = mesh.BoneIndices[v * influences + s];
                                    if ( !part.PaletteIndex.ContainsKey( bone ) && !newBones.Contains( bone ) ) newBones.Add( bone );
                                }
                            }

                            if ( part.Palette.Count + newBones.Count > MaxPaletteBones ) fits = false;
                            else if ( part.VertexCount + newVertices > VertexBudget( Math.Max( part.MorphIds.Count, morphIds.Length ) ) ) fits = false;
                        }

                        if ( !fits )
                        {
                            if ( part != null ) part.Closed = true;
                            part = new Part { Material = material };
                            parts.Add( part );
                            open[subMesh.Material] = part;
                            map = null;
                        }

                        if ( map == null )
                        {
                            map = new Dictionary<int, int>();
                            segments.Add( new KeyValuePair<Part, Dictionary<int, int>>( part, map ) );
                            part.MorphIds.UnionWith( morphIds );
                        }

                        foreach ( var v in corner )
                        {
                            if ( !map.TryGetValue( v, out var index ) )
                            {
                                index = AddVertex( part, mesh, v );
                                map[v] = index;
                            }

                            part.Indices.Add( index );
                        }
                    }

                    // The blend shapes of the vertices each segment took
                    foreach ( var segment in segments )
                    {
                        for ( var m = 0; m < mesh.Morphs.Count; m++ )
                        {
                            var morph = mesh.Morphs[m];
                            MorphDeltas deltas = null;
                            for ( var i = 0; i < morph.Indices.Length; i++ )
                            {
                                if ( !segment.Value.TryGetValue( morph.Indices[i], out var vertex ) ) continue;
                                if ( deltas == null && !segment.Key.Morphs.TryGetValue( morphIds[m], out deltas ) )
                                {
                                    deltas = new MorphDeltas();
                                    segment.Key.Morphs[morphIds[m]] = deltas;
                                }

                                deltas.Vertices.Add( vertex );
                                deltas.Positions.Add( Coords.Position( morph.Positions[i] ) );
                                deltas.Normals.Add( Coords.Direction( morph.Normals[i] ) );
                            }
                        }
                    }
                }
            }

            parts.RemoveAll( p => p.Indices.Count == 0 );
            return parts;
        }

        private static readonly float[] weightBuffer = new float[4];
        private static readonly int[] boneBuffer = new int[4];
        private static readonly byte[] byteBuffer = new byte[4];

        private static int AddVertex( Part part, MeshData mesh, int v )
        {
            var index = part.Positions.Count;
            part.Positions.Add( Coords.Position( mesh.Positions[v] ) );
            part.Normals.Add( Coords.Direction( mesh.Normals[v] ).normalized );

            var tangent = mesh.Tangents[v];
            var direction = Coords.Direction( new Vector3( tangent.x, tangent.y, tangent.z ) );
            part.Tangents.Add( new Vector4( direction.x, direction.y, direction.z, tangent.w ) );

            // Unity counts a texture's rows from the bottom, s&box from the top
            part.Uvs.Add( new Vector2( mesh.Uvs[v].x, 1f - mesh.Uvs[v].y ) );

            // Up to four bones, as bytes that add up to 255
            var influences = Math.Min( 4, mesh.Influences );
            var total = 0f;
            for ( var s = 0; s < 4; s++ )
            {
                weightBuffer[s] = s < influences ? Mathf.Max( 0f, mesh.BoneWeights[v * mesh.Influences + s] ) : 0f;
                boneBuffer[s] = s < influences ? mesh.BoneIndices[v * mesh.Influences + s] : 0;
                total += weightBuffer[s];
            }

            if ( total <= 0f )
            {
                weightBuffer[0] = 1f;
                total = 1f;
            }

            var sum = 0;
            var largest = 0;
            for ( var s = 0; s < 4; s++ )
            {
                byteBuffer[s] = (byte)Mathf.Clamp( Mathf.RoundToInt( weightBuffer[s] / total * 255f ), 0, 255 );
                sum += byteBuffer[s];
                if ( weightBuffer[s] > weightBuffer[largest] ) largest = s;
            }

            byteBuffer[largest] = (byte)Mathf.Clamp( byteBuffer[largest] + 255 - sum, 0, 255 );

            for ( var s = 0; s < 4; s++ )
            {
                var slot = 0;
                if ( byteBuffer[s] > 0 )
                {
                    if ( !part.PaletteIndex.TryGetValue( boneBuffer[s], out slot ) )
                    {
                        slot = part.Palette.Count;
                        part.Palette.Add( boneBuffer[s] );
                        part.PaletteIndex[boneBuffer[s]] = slot;
                    }
                }

                part.BoneIndices.Add( (byte)slot );
                part.BoneWeights.Add( byteBuffer[s] );
            }

            return index;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Sections

        private static byte[] Skeleton( ModelData model )
        {
            using ( var stream = new MemoryStream() )
            using ( var w = new BinaryWriter( stream ) )
            {
                w.Write( (ushort)model.Bones.Count );
                foreach ( var bone in model.Bones )
                {
                    w.Write( (short)bone.Parent );
                    Write( w, Coords.Position( bone.Position ) );
                    var rotation = Coords.ModelRotation( bone.Rotation );
                    w.Write( rotation.x );
                    w.Write( rotation.y );
                    w.Write( rotation.z );
                    w.Write( rotation.w );
                }

                w.Flush();
                return stream.ToArray();
            }
        }

        // A .vmat names a texture by its input ("TextureColor"); a material made in the game sets the shader's field
        private static string TextureField( string key )
        {
            var name = key.StartsWith( "Texture", StringComparison.Ordinal ) ? key.Substring( 7 ) : key;
            return name == "Color" ? "ColorMap" : name;
        }

        private static byte[] Materials( IList<Vmat> materials, int textureCount )
        {
            using ( var stream = new MemoryStream() )
            using ( var w = new BinaryWriter( stream ) )
            {
                w.Write( (ushort)materials.Count );
                foreach ( var material in materials )
                {
                    var entries = material.Entries.ToList();
                    Write( w, material.Shader );
                    w.Write( (ushort)entries.Count );
                    foreach ( var entry in entries )
                    {
                        w.Write( (byte)entry.Kind );
                        Write( w, entry.Kind == Vmat.EntryKind.Texture ? TextureField( entry.Key ) : entry.Key );
                        w.Write( entry.Value.x );
                        w.Write( entry.Value.y );
                        w.Write( entry.Value.z );
                        w.Write( entry.Value.w );

                        var texture = -1;
                        if ( entry.Kind == Vmat.EntryKind.Texture && entry.Texture != null && entry.Texture.StartsWith( TextureExporter.BundleReference, StringComparison.Ordinal ) )
                        {
                            texture = int.Parse( entry.Texture.Substring( TextureExporter.BundleReference.Length ), System.Globalization.CultureInfo.InvariantCulture );
                            if ( texture >= textureCount ) texture = -1;
                        }

                        w.Write( (short)texture );
                    }
                }

                w.Flush();
                return stream.ToArray();
            }
        }

        private static byte[] Geometry( List<Part> parts )
        {
            using ( var stream = new MemoryStream() )
            using ( var w = new BinaryWriter( stream ) )
            {
                w.Write( (ushort)parts.Count );
                foreach ( var part in parts )
                {
                    w.Write( (ushort)part.Material );
                    w.Write( (ushort)part.Palette.Count );
                    w.Write( (uint)part.VertexCount );
                    w.Write( (uint)part.Indices.Count );
                    w.Write( (ushort)part.Morphs.Count );
                    w.Write( (ushort)0 );

                    foreach ( var bone in part.Palette ) w.Write( (ushort)bone );
                    foreach ( var p in part.Positions ) Write( w, p );
                    foreach ( var n in part.Normals ) Write( w, n );
                    foreach ( var t in part.Tangents )
                    {
                        w.Write( t.x );
                        w.Write( t.y );
                        w.Write( t.z );
                        w.Write( t.w );
                    }

                    foreach ( var uv in part.Uvs )
                    {
                        w.Write( uv.x );
                        w.Write( uv.y );
                    }

                    w.Write( part.BoneIndices.ToArray() );
                    w.Write( part.BoneWeights.ToArray() );
                    foreach ( var index in part.Indices ) w.Write( (uint)index );

                    foreach ( var morph in part.Morphs )
                    {
                        w.Write( (ushort)morph.Key );
                        w.Write( (ushort)0 );
                        w.Write( (uint)morph.Value.Vertices.Count );
                        foreach ( var vertex in morph.Value.Vertices ) w.Write( (uint)vertex );
                        foreach ( var p in morph.Value.Positions ) Write( w, p );
                        foreach ( var n in morph.Value.Normals ) Write( w, n );
                    }
                }

                w.Flush();
                return stream.ToArray();
            }
        }

        private static byte[] Textures( IList<BundledTexture> textures )
        {
            using ( var stream = new MemoryStream() )
            using ( var w = new BinaryWriter( stream ) )
            {
                w.Write( (ushort)textures.Count );
                foreach ( var texture in textures )
                {
                    w.Write( (ushort)texture.Width );
                    w.Write( (ushort)texture.Height );
                    w.Write( texture.Format );
                    w.Write( (byte)texture.MipCount );
                    w.Write( (byte)( texture.Srgb ? 1 : 0 ) );
                    w.Write( (byte)0 );
                    w.Write( (uint)texture.Data.Length );
                }

                foreach ( var texture in textures ) w.Write( texture.Data );
                w.Flush();
                return stream.ToArray();
            }
        }

        private static void Write( BinaryWriter w, Vector3 v )
        {
            w.Write( v.x );
            w.Write( v.y );
            w.Write( v.z );
        }

        // A short ASCII text: its length in one byte, then its characters
        private static void Write( BinaryWriter w, string text )
        {
            var bytes = Encoding.ASCII.GetBytes( text ?? "" );
            if ( bytes.Length > 255 ) throw new InvalidOperationException( "A name of the bundle is longer than 255 characters: " + text );
            w.Write( (byte)bytes.Length );
            w.Write( bytes );
        }

        /// <summary>
        /// The file: a header, a table of sections, then each section compressed on its own, so a reader takes the ones it
        /// wants and a server can rewrite one without touching the others.
        /// </summary>
        private static byte[] Container( List<KeyValuePair<string, byte[]>> sections )
        {
            const int headerSize = 16;
            const int entrySize = 20;

            var stored = new List<byte[]>();
            foreach ( var section in sections )
            {
                using ( var packed = new MemoryStream() )
                {
                    // Block compressed textures gain little from a slow pass
                    var level = section.Value.Length > 16 * 1024 * 1024 ? System.IO.Compression.CompressionLevel.Fastest : System.IO.Compression.CompressionLevel.Optimal;
                    using ( var deflate = new DeflateStream( packed, level, true ) )
                    {
                        deflate.Write( section.Value, 0, section.Value.Length );
                    }

                    stored.Add( packed.ToArray() );
                }
            }

            using ( var stream = new MemoryStream() )
            using ( var w = new BinaryWriter( stream ) )
            {
                w.Write( Magic );
                w.Write( (ushort)Version );
                w.Write( (ushort)sections.Count );
                w.Write( (uint)0 );

                var offset = headerSize + entrySize * sections.Count;
                for ( var i = 0; i < sections.Count; i++ )
                {
                    w.Write( Encoding.ASCII.GetBytes( sections[i].Key ) );
                    w.Write( (uint)1 );   // 0 stored as it is, 1 deflate
                    w.Write( (uint)stored[i].Length );
                    w.Write( (uint)sections[i].Value.Length );
                    w.Write( (uint)offset );
                    offset += stored[i].Length;
                }

                foreach ( var bytes in stored ) w.Write( bytes );
                w.Flush();
                return stream.ToArray();
            }
        }
    }
}
