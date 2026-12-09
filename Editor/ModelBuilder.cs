using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace VRChatToSbox
{
    /// <summary>A bone of the exported skeleton, in the avatar's space: metres, Unity's axes, no scale.</summary>
    internal sealed class BoneData
    {
        public string Name;
        public int Parent = -1;
        public Transform Source;
        public Vector3 Position;
        public Quaternion Rotation;
    }

    /// <summary>A blend shape: what it moves, and by how much, in the avatar's space.</summary>
    internal sealed class MorphData
    {
        public string Name;
        public string SourceName;
        public int[] Indices;
        public Vector3[] Positions;
        public Vector3[] Normals;
    }

    internal sealed class SubMeshData
    {
        public Material Material;
        public int[] Triangles;
    }

    /// <summary>A mesh baked into the avatar's space in the pose the avatar is in.</summary>
    internal sealed class MeshData
    {
        public string Name;
        public Renderer Source;
        public Vector3[] Positions;
        public Vector3[] Normals;

        /// <summary>The direction a texture's columns run in, and in w the side its rows run to: 1 or -1.</summary>
        public Vector4[] Tangents;

        public Vector2[] Uvs;

        /// <summary>How many bones weigh on a vertex at most: the stride of the two arrays below.</summary>
        public int Influences;

        public int[] BoneIndices;
        public float[] BoneWeights;
        public readonly List<SubMeshData> SubMeshes = new List<SubMeshData>();
        public readonly List<MorphData> Morphs = new List<MorphData>();
    }

    /// <summary>
    /// The avatar as the model file needs it: one skeleton without scale, and every visible mesh skinned to it.
    ///
    /// The meshes are rebuilt where their vertices are now, blend shapes included, so the pose the avatar stands in becomes
    /// the model's bind pose and scaled or mirrored bones leave nothing behind.
    /// </summary>
    internal sealed class ModelData
    {
        public readonly List<BoneData> Bones = new List<BoneData>();
        public readonly Dictionary<Transform, int> BoneIndex = new Dictionary<Transform, int>();
        public readonly List<MeshData> Meshes = new List<MeshData>();

        /// <summary>The model's name of every blend shape, by the name it has in Unity.</summary>
        public readonly Dictionary<string, string> MorphNames = new Dictionary<string, string>();

        /// <summary>The blend shapes' names in Unity, in the order they were met: a blend shape's place here is its number.</summary>
        public readonly List<string> MorphSources = new List<string>();

        /// <summary>
        /// Name the bones and the blend shapes by their numbers (b12, m3) instead of the names they have in Unity: for an
        /// avatar bundle, which carries no name.
        /// </summary>
        public bool Anonymous;

        public Matrix4x4 ToAvatar;
        public Quaternion ToAvatarRotation;

        public string BoneName( Transform source )
        {
            if ( source == null || !BoneIndex.TryGetValue( source, out var index ) ) return null;
            return Anonymous ? "b" + index.ToString( System.Globalization.CultureInfo.InvariantCulture ) : Bones[index].Name;
        }

        /// <summary>The number of a blend shape, by the name it has in Unity, or -1.</summary>
        public int MorphId( string sourceName )
        {
            return sourceName != null ? MorphSources.IndexOf( sourceName ) : -1;
        }

        /// <summary>The nearest exported bone at or above a transform.</summary>
        public string NearestBoneName( Transform source )
        {
            for ( var t = source; t != null; t = t.parent )
            {
                if ( BoneIndex.TryGetValue( t, out var index ) ) return Bones[index].Name;
            }

            return null;
        }

        public Transform NearestBone( Transform source )
        {
            for ( var t = source; t != null; t = t.parent )
            {
                if ( BoneIndex.ContainsKey( t ) ) return t;
            }

            return null;
        }

        public string MorphName( string sourceName )
        {
            if ( sourceName == null || !MorphNames.TryGetValue( sourceName, out var name ) ) return null;
            return Anonymous ? "m" + MorphId( sourceName ).ToString( System.Globalization.CultureInfo.InvariantCulture ) : name;
        }

        /// <summary>Every blend shape's name in the model, in the order of their numbers.</summary>
        public List<string> AllMorphNames()
        {
            return MorphSources.Select( MorphName ).ToList();
        }

        public int VertexCount => Meshes.Sum( m => m.Positions.Length );

        public int TriangleCount => Meshes.Sum( m => m.SubMeshes.Sum( s => s.Triangles.Length / 3 ) );
    }

    internal static class ModelBuilder
    {
        /// <param name="extraBones">Transforms to keep as bones although no vertex is weighted to them.</param>
        public static ModelData Build( GameObject avatar, IEnumerable<Transform> extraBones, ExportSettings settings, ExportReport report )
        {
            var root = avatar.transform;
            var model = new ModelData
            {
                ToAvatar = Matrix4x4.TRS( root.position, root.rotation, Vector3.one ).inverse,
                ToAvatarRotation = Quaternion.Inverse( root.rotation ),
            };

            var renderers = CollectRenderers( avatar, report );
            var required = new HashSet<Transform>();
            foreach ( var renderer in renderers ) CollectBones( renderer, required );
            foreach ( var bone in extraBones )
            {
                if ( bone != null && bone != root ) required.Add( bone );
            }

            foreach ( var bone in required.ToArray() )
            {
                for ( var t = bone.parent; t != null && t != root; t = t.parent ) required.Add( t );
            }

            required.Remove( root );
            BuildSkeleton( root, required, model );

            var names = new NameTable();
            foreach ( var bone in model.Bones ) names.Reserve( bone.Name );
            var morphNames = new NameTable( "" );

            foreach ( var renderer in renderers )
            {
                var mesh = BuildMesh( renderer, model, morphNames, settings, report );
                if ( mesh == null ) continue;
                mesh.Name = names.Unique( renderer.name, "mesh" );
                model.Meshes.Add( mesh );
            }

            return model;
        }

        private static Mesh SharedMesh( Renderer renderer )
        {
            if ( renderer is SkinnedMeshRenderer skinned ) return skinned.sharedMesh;
            var filter = renderer.GetComponent<MeshFilter>();
            return filter != null ? filter.sharedMesh : null;
        }

        private static List<Renderer> CollectRenderers( GameObject avatar, ExportReport report )
        {
            var renderers = new List<Renderer>();
            foreach ( var renderer in avatar.GetComponentsInChildren<Renderer>( true ) )
            {
                if ( !( renderer is SkinnedMeshRenderer ) && !( renderer is MeshRenderer ) ) continue;
                if ( !renderer.enabled || !renderer.gameObject.activeInHierarchy ) continue;
                if ( IsEditorOnly( renderer.transform, avatar.transform ) ) continue;

                var mesh = SharedMesh( renderer );
                if ( mesh == null || mesh.vertexCount == 0 ) continue;
                renderers.Add( renderer );
            }

            if ( renderers.Count == 0 ) report.Error( "The avatar has no visible mesh." );
            return renderers;
        }

        private static bool IsEditorOnly( Transform transform, Transform root )
        {
            for ( var t = transform; t != null && t != root; t = t.parent )
            {
                if ( t.CompareTag( "EditorOnly" ) ) return true;
            }

            return false;
        }

        /// <summary>Whether Unity skins the mesh: it has bones, a bind pose for each and a weight for every vertex.</summary>
        private static bool IsSkinned( Renderer renderer, Mesh mesh, out Transform[] bones )
        {
            bones = null;
            if ( !( renderer is SkinnedMeshRenderer skinned ) ) return false;
            bones = skinned.bones;
            return bones != null && bones.Length > 0 && mesh.bindposes.Length == bones.Length && mesh.boneWeights.Length == mesh.vertexCount;
        }

        private static void CollectBones( Renderer renderer, HashSet<Transform> required )
        {
            var mesh = SharedMesh( renderer );
            if ( !IsSkinned( renderer, mesh, out var bones ) )
            {
                required.Add( renderer.transform );
                return;
            }

            var used = new bool[bones.Length];
            var rigid = false;
            foreach ( var weight in mesh.boneWeights )
            {
                var any = false;
                any |= Mark( used, weight.boneIndex0, weight.weight0 );
                any |= Mark( used, weight.boneIndex1, weight.weight1 );
                any |= Mark( used, weight.boneIndex2, weight.weight2 );
                any |= Mark( used, weight.boneIndex3, weight.weight3 );
                rigid |= !any;
            }

            for ( var i = 0; i < bones.Length; i++ )
            {
                if ( !used[i] ) continue;
                if ( bones[i] != null ) required.Add( bones[i] );
                else rigid = true;
            }

            if ( rigid ) required.Add( renderer.transform );
        }

        private static bool Mark( bool[] used, int index, float weight )
        {
            if ( weight <= 0f || index < 0 || index >= used.Length ) return false;
            used[index] = true;
            return true;
        }

        private static void BuildSkeleton( Transform root, HashSet<Transform> required, ModelData model )
        {
            var names = new NameTable();
            var ordered = root.SelfAndDescendants().Where( required.Contains ).ToList();
            // Bones kept outside the avatar's hierarchy come last, as roots
            ordered.AddRange( required.Where( t => !t.IsUnder( root ) ) );

            foreach ( var source in ordered )
            {
                var bone = new BoneData
                {
                    Name = names.Unique( source.name, "bone" ),
                    Source = source,
                    Position = model.ToAvatar.MultiplyPoint3x4( source.position ),
                    Rotation = model.ToAvatarRotation * source.rotation,
                };

                if ( source.parent != null && model.BoneIndex.TryGetValue( source.parent, out var parent ) ) bone.Parent = parent;
                model.BoneIndex[source] = model.Bones.Count;
                model.Bones.Add( bone );
            }
        }

        private static MeshData BuildMesh( Renderer renderer, ModelData model, NameTable morphNames, ExportSettings settings, ExportReport report )
        {
            var mesh = SharedMesh( renderer );
            var count = mesh.vertexCount;
            var positions = mesh.vertices;
            var normals = mesh.normals;
            var uvs = mesh.uv;
            if ( normals.Length != count )
            {
                var copy = Object.Instantiate( mesh );
                copy.RecalculateNormals();
                normals = copy.normals;
                Object.DestroyImmediate( copy );
            }

            if ( uvs.Length != count ) uvs = new Vector2[count];

            var tangents = mesh.tangents;
            if ( tangents.Length != count )
            {
                var copy = Object.Instantiate( mesh );
                copy.RecalculateTangents();
                tangents = copy.tangents;
                Object.DestroyImmediate( copy );
                if ( tangents.Length != count ) tangents = new Vector4[count];
            }

            // The blend shapes at the weights they are set to are part of the avatar's look
            var skinnedRenderer = renderer as SkinnedMeshRenderer;
            var shapeCount = mesh.blendShapeCount;
            var deltaPositions = new Vector3[count];
            var deltaNormals = new Vector3[count];
            if ( skinnedRenderer != null )
            {
                for ( var shape = 0; shape < shapeCount; shape++ )
                {
                    var weight = skinnedRenderer.GetBlendShapeWeight( shape );
                    if ( Mathf.Abs( weight ) < 0.01f ) continue;
                    var frame = mesh.GetBlendShapeFrameCount( shape ) - 1;
                    var frameWeight = mesh.GetBlendShapeFrameWeight( shape, frame );
                    if ( Mathf.Abs( frameWeight ) < 0.0001f ) continue;
                    mesh.GetBlendShapeFrameVertices( shape, frame, deltaPositions, deltaNormals, null );
                    var amount = weight / frameWeight;
                    for ( var v = 0; v < count; v++ )
                    {
                        positions[v] += deltaPositions[v] * amount;
                        normals[v] += deltaNormals[v] * amount;
                    }
                }
            }

            // Where each vertex is now: its bones' matrices blended by its weights
            var rigidMatrix = model.ToAvatar * renderer.transform.localToWorldMatrix;
            var rigidBone = model.BoneIndex.TryGetValue( renderer.transform, out var rigidIndex ) ? rigidIndex : 0;
            var skinned = IsSkinned( renderer, mesh, out var bones );
            var matrices = new Matrix4x4[count];
            var boneIndices = new int[count * 4];
            var boneWeights = new float[count * 4];
            var influences = 1;

            if ( skinned )
            {
                var bindPoses = mesh.bindposes;
                var weights = mesh.boneWeights;
                var skin = new Matrix4x4[bones.Length];
                var target = new int[bones.Length];
                for ( var i = 0; i < bones.Length; i++ )
                {
                    if ( bones[i] != null && model.BoneIndex.TryGetValue( bones[i], out var index ) )
                    {
                        skin[i] = model.ToAvatar * bones[i].localToWorldMatrix * bindPoses[i];
                        target[i] = index;
                    }
                    else
                    {
                        skin[i] = rigidMatrix;
                        target[i] = rigidBone;
                    }
                }

                var slots = new int[4];
                var amounts = new float[4];
                for ( var v = 0; v < count; v++ )
                {
                    var weight = weights[v];
                    slots[0] = weight.boneIndex0; amounts[0] = weight.weight0;
                    slots[1] = weight.boneIndex1; amounts[1] = weight.weight1;
                    slots[2] = weight.boneIndex2; amounts[2] = weight.weight2;
                    slots[3] = weight.boneIndex3; amounts[3] = weight.weight3;

                    var total = 0f;
                    for ( var s = 0; s < 4; s++ )
                    {
                        if ( amounts[s] <= 0f || slots[s] < 0 || slots[s] >= bones.Length ) amounts[s] = 0f;
                        total += amounts[s];
                    }

                    if ( total <= 0f )
                    {
                        matrices[v] = rigidMatrix;
                        boneIndices[v * 4] = rigidBone;
                        boneWeights[v * 4] = 1f;
                        continue;
                    }

                    var matrix = new Matrix4x4();
                    var used = 0;
                    for ( var s = 0; s < 4; s++ )
                    {
                        if ( amounts[s] <= 0f ) continue;
                        var amount = amounts[s] / total;
                        var bone = skin[slots[s]];
                        for ( var e = 0; e < 16; e++ ) matrix[e] += bone[e] * amount;
                        boneIndices[v * 4 + used] = target[slots[s]];
                        boneWeights[v * 4 + used] = amount;
                        used++;
                    }

                    matrices[v] = matrix;
                    if ( used > influences ) influences = used;
                }
            }
            else
            {
                for ( var v = 0; v < count; v++ )
                {
                    matrices[v] = rigidMatrix;
                    boneIndices[v * 4] = rigidBone;
                    boneWeights[v * 4] = 1f;
                }
            }

            var data = new MeshData
            {
                Source = renderer,
                Positions = new Vector3[count],
                Normals = new Vector3[count],
                Tangents = new Vector4[count],
                Uvs = uvs,
                Influences = influences,
                BoneIndices = new int[count * influences],
                BoneWeights = new float[count * influences],
            };

            var mirrored = new bool[count];
            for ( var v = 0; v < count; v++ )
            {
                var matrix = matrices[v];
                data.Positions[v] = matrix.MultiplyPoint3x4( positions[v] );
                var normal = matrix.MultiplyVector( normals[v] );
                data.Normals[v] = normal.sqrMagnitude > 1e-12f ? normal.normalized : Vector3.up;
                mirrored[v] = Determinant3( matrix ) < 0f;
                // Square to the normal, which blend shapes and bad imports do not keep it: a normal map needs it so
                var tangent = matrix.MultiplyVector( new Vector3( tangents[v].x, tangents[v].y, tangents[v].z ) );
                tangent -= data.Normals[v] * Vector3.Dot( tangent, data.Normals[v] );
                if ( tangent.sqrMagnitude < 1e-6f ) tangent = Vector3.Cross( data.Normals[v], Mathf.Abs( data.Normals[v].y ) < 0.9f ? Vector3.up : Vector3.right );
                tangent = tangent.normalized;
                var side = tangents[v].w < 0f ? -1f : 1f;
                data.Tangents[v] = new Vector4( tangent.x, tangent.y, tangent.z, mirrored[v] ? -side : side );
                for ( var s = 0; s < influences; s++ )
                {
                    data.BoneIndices[v * influences + s] = boneIndices[v * 4 + s];
                    data.BoneWeights[v * influences + s] = boneWeights[v * 4 + s];
                }
            }

            var materials = renderer.sharedMaterials;
            for ( var s = 0; s < mesh.subMeshCount; s++ )
            {
                var material = s < materials.Length ? materials[s] : null;
                if ( material == null ) continue;
                if ( mesh.GetTopology( s ) != MeshTopology.Triangles )
                {
                    report.Warn( $"Mesh '{renderer.name}': submesh {s} is not made of triangles and is left out." );
                    continue;
                }

                var triangles = mesh.GetTriangles( s );
                // A mirrored bone turns its triangles inside out
                for ( var t = 0; t + 2 < triangles.Length; t += 3 )
                {
                    if ( !mirrored[triangles[t]] ) continue;
                    var swap = triangles[t + 1];
                    triangles[t + 1] = triangles[t + 2];
                    triangles[t + 2] = swap;
                }

                if ( triangles.Length >= 3 ) data.SubMeshes.Add( new SubMeshData { Material = material, Triangles = triangles } );
            }

            if ( data.SubMeshes.Count == 0 ) return null;

            if ( skinnedRenderer != null && settings.ExportBlendShapes )
            {
                var epsilon = settings.BlendShapeEpsilon * settings.BlendShapeEpsilon;
                var indices = new List<int>();
                for ( var shape = 0; shape < shapeCount; shape++ )
                {
                    var sourceName = mesh.GetBlendShapeName( shape );
                    if ( settings.BlendShapeFilter != null && !settings.BlendShapeFilter.Contains( sourceName ) ) continue;

                    var frame = mesh.GetBlendShapeFrameCount( shape ) - 1;
                    mesh.GetBlendShapeFrameVertices( shape, frame, deltaPositions, deltaNormals, null );

                    indices.Clear();
                    for ( var v = 0; v < count; v++ )
                    {
                        if ( matrices[v].MultiplyVector( deltaPositions[v] ).sqrMagnitude > epsilon ) indices.Add( v );
                    }

                    if ( indices.Count == 0 ) continue;

                    if ( !model.MorphNames.TryGetValue( sourceName, out var name ) )
                    {
                        name = morphNames.Unique( MorphName( sourceName ), "morph" );
                        model.MorphNames[sourceName] = name;
                        model.MorphSources.Add( sourceName );
                    }

                    var morph = new MorphData
                    {
                        Name = name,
                        SourceName = sourceName,
                        Indices = indices.ToArray(),
                        Positions = new Vector3[indices.Count],
                        Normals = new Vector3[indices.Count],
                    };

                    for ( var i = 0; i < morph.Indices.Length; i++ )
                    {
                        var v = morph.Indices[i];
                        morph.Positions[i] = matrices[v].MultiplyVector( deltaPositions[v] );
                        morph.Normals[i] = matrices[v].MultiplyVector( deltaNormals[v] );
                    }

                    data.Morphs.Add( morph );
                }
            }

            return data;
        }

        // A delta state's name is split at its underscores into the controls it corrects, so a morph's name has none
        private static string MorphName( string sourceName )
        {
            var text = new System.Text.StringBuilder();
            var upper = false;
            foreach ( var c in sourceName ?? "" )
            {
                if ( c < 128 && char.IsLetterOrDigit( c ) )
                {
                    text.Append( upper && text.Length > 0 ? char.ToUpperInvariant( c ) : c );
                    upper = false;
                }
                else
                {
                    upper = true;
                }
            }

            return text.ToString();
        }

        private static float Determinant3( Matrix4x4 m )
        {
            return m.m00 * ( m.m11 * m.m22 - m.m12 * m.m21 )
                 - m.m01 * ( m.m10 * m.m22 - m.m12 * m.m20 )
                 + m.m02 * ( m.m10 * m.m21 - m.m11 * m.m20 );
        }
    }
}
