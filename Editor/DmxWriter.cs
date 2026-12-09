using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace VRChatToSbox
{
    /// <summary>
    /// Writes the model as a DMX file, the mesh format the engine's own characters use (text encoding, "model" format 22).
    ///
    /// It holds what a VRChat avatar needs and FBX loses on the way: a blend shape lists only the vertices it moves, and
    /// two vertices at the same place stay two vertices, so closed lips still open.
    /// </summary>
    internal static class DmxWriter
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        /// <param name="materialName">The name a material is written under, which the .vmdl remaps to its .vmat.</param>
        public static void Write( string path, ModelData model, Func<Material, string> materialName )
        {
            using ( var stream = new StreamWriter( path, false, new UTF8Encoding( false ), 1 << 16 ) )
            {
                stream.NewLine = "\n";
                new Writer( stream, model, materialName ).Write();
            }
        }

        private sealed class Writer
        {
            private readonly StreamWriter o;
            private readonly ModelData model;
            private readonly Func<Material, string> materialName;
            private readonly string modelId = Id();
            private readonly string[] jointIds;
            private readonly string[] dagIds;
            private readonly string[] meshIds;

            public Writer( StreamWriter stream, ModelData model, Func<Material, string> materialName )
            {
                o = stream;
                this.model = model;
                this.materialName = materialName;
                jointIds = model.Bones.Select( b => Id() ).ToArray();
                dagIds = model.Meshes.Select( m => Id() ).ToArray();
                meshIds = model.Meshes.Select( m => Id() ).ToArray();
            }

            private static string Id() => Guid.NewGuid().ToString();

            private static string F( float value ) => value.ToString( "0.######", Invariant );

            private static string V( Vector3 v ) => F( v.x ) + " " + F( v.y ) + " " + F( v.z );

            private static string Q( Quaternion q ) => F( q.x ) + " " + F( q.y ) + " " + F( q.z ) + " " + F( q.w );

            public void Write()
            {
                o.WriteLine( "<!-- dmx encoding keyvalues2 4 format model 22 -->" );
                WriteRoot();
                WriteModel();
                for ( var i = 0; i < model.Bones.Count; i++ ) WriteJoint( i );
                for ( var i = 0; i < model.Meshes.Count; i++ ) WriteMesh( i );
            }

            private void WriteRoot()
            {
                o.WriteLine( "\"DmElement\"" );
                o.WriteLine( "{" );
                o.WriteLine( "\t\"id\" \"elementid\" \"" + Id() + "\"" );
                o.WriteLine( "\t\"name\" \"string\" \"root\"" );
                o.WriteLine( "\t\"model\" \"element\" \"" + modelId + "\"" );
                o.WriteLine( "\t\"skeleton\" \"element\" \"" + modelId + "\"" );

                // One control per blend shape, each driving the delta states of its name
                var controls = new List<string>();
                var seen = new HashSet<string>();
                var targets = new List<string>();
                for ( var i = 0; i < model.Meshes.Count; i++ )
                {
                    if ( model.Meshes[i].Morphs.Count == 0 ) continue;
                    targets.Add( meshIds[i] );
                    foreach ( var morph in model.Meshes[i].Morphs )
                    {
                        if ( seen.Add( morph.Name ) ) controls.Add( morph.Name );
                    }
                }

                if ( controls.Count > 0 )
                {
                    o.WriteLine( "\t\"combinationOperator\" \"DmeCombinationOperator\"" );
                    o.WriteLine( "\t{" );
                    o.WriteLine( "\t\t\"id\" \"elementid\" \"" + Id() + "\"" );
                    o.WriteLine( "\t\t\"name\" \"string\" \"\"" );
                    o.WriteLine( "\t\t\"controls\" \"element_array\"" );
                    o.WriteLine( "\t\t[" );
                    for ( var i = 0; i < controls.Count; i++ )
                    {
                        o.WriteLine( "\t\t\t\"DmeCombinationInputControl\"" );
                        o.WriteLine( "\t\t\t{" );
                        o.WriteLine( "\t\t\t\t\"id\" \"elementid\" \"" + Id() + "\"" );
                        o.WriteLine( "\t\t\t\t\"name\" \"string\" \"" + controls[i] + "\"" );
                        o.WriteLine( "\t\t\t\t\"rawControlNames\" \"string_array\"" );
                        o.WriteLine( "\t\t\t\t[" );
                        o.WriteLine( "\t\t\t\t\t\"" + controls[i] + "\"" );
                        o.WriteLine( "\t\t\t\t]" );
                        o.WriteLine( "\t\t\t\t\"stereo\" \"bool\" \"0\"" );
                        o.WriteLine( "\t\t\t\t\"eyelid\" \"bool\" \"0\"" );
                        o.WriteLine( "\t\t\t\t\"wrinkleScales\" \"float_array\"" );
                        o.WriteLine( "\t\t\t\t[" );
                        o.WriteLine( "\t\t\t\t\t\"0\"" );
                        o.WriteLine( "\t\t\t\t]" );
                        o.WriteLine( "\t\t\t}" + ( i + 1 < controls.Count ? "," : "" ) );
                    }

                    o.WriteLine( "\t\t]" );
                    Array( "\t\t", "controlValues", "vector3_array", controls.Count, i => "0 0.5 0.5" );
                    Array( "\t\t", "controlValuesLagged", "vector3_array", controls.Count, i => "0 0.5 0.5" );
                    o.WriteLine( "\t\t\"useLaggedValues\" \"bool\" \"0\"" );
                    o.WriteLine( "\t\t\"targets\" \"element_array\"" );
                    o.WriteLine( "\t\t[" );
                    for ( var i = 0; i < targets.Count; i++ ) o.WriteLine( "\t\t\t\"element\" \"" + targets[i] + "\"" + ( i + 1 < targets.Count ? "," : "" ) );
                    o.WriteLine( "\t\t]" );
                    o.WriteLine( "\t}" );
                }

                o.WriteLine( "}" );
                o.WriteLine();
            }

            private void WriteModel()
            {
                o.WriteLine( "\"DmeModel\"" );
                o.WriteLine( "{" );
                o.WriteLine( "\t\"id\" \"elementid\" \"" + modelId + "\"" );
                o.WriteLine( "\t\"name\" \"string\" \"model\"" );
                Transform( "\t", "model", Vector3.zero, Quaternion.identity );
                o.WriteLine( "\t\"visible\" \"bool\" \"1\"" );

                var children = new List<string>();
                for ( var i = 0; i < model.Bones.Count; i++ )
                {
                    if ( model.Bones[i].Parent < 0 ) children.Add( jointIds[i] );
                }

                children.AddRange( dagIds );
                Elements( "\t", "children", children );
                // A vertex names its bones by their place in this list: the joints first, in the skeleton's order
                Elements( "\t", "jointList", jointIds.Concat( dagIds ).ToList() );

                o.WriteLine( "\t\"upAxis\" \"string\" \"Z\"" );
                o.WriteLine( "\t\"axisSystem\" \"DmeAxisSystem\"" );
                o.WriteLine( "\t{" );
                o.WriteLine( "\t\t\"id\" \"elementid\" \"" + Id() + "\"" );
                o.WriteLine( "\t\t\"name\" \"string\" \"\"" );
                o.WriteLine( "\t\t\"upAxis\" \"int\" \"3\"" );
                o.WriteLine( "\t\t\"forwardParity\" \"int\" \"-2\"" );
                o.WriteLine( "\t\t\"coordSys\" \"int\" \"0\"" );
                o.WriteLine( "\t}" );
                o.WriteLine( "}" );
                o.WriteLine();
            }

            private void WriteJoint( int index )
            {
                var bone = model.Bones[index];
                var position = bone.Position;
                var rotation = bone.Rotation;
                if ( bone.Parent >= 0 )
                {
                    var parent = model.Bones[bone.Parent];
                    var inverse = Quaternion.Inverse( parent.Rotation );
                    position = inverse * ( bone.Position - parent.Position );
                    rotation = inverse * bone.Rotation;
                }

                o.WriteLine( "\"DmeJoint\"" );
                o.WriteLine( "{" );
                o.WriteLine( "\t\"id\" \"elementid\" \"" + jointIds[index] + "\"" );
                o.WriteLine( "\t\"name\" \"string\" \"" + bone.Name + "\"" );
                Transform( "\t", bone.Name, Coords.FilePosition( position ), Coords.FileRotation( rotation ) );
                o.WriteLine( "\t\"visible\" \"bool\" \"1\"" );

                var children = new List<string>();
                for ( var i = 0; i < model.Bones.Count; i++ )
                {
                    if ( model.Bones[i].Parent == index ) children.Add( jointIds[i] );
                }

                Elements( "\t", "children", children );
                o.WriteLine( "}" );
                o.WriteLine();
            }

            private void WriteMesh( int index )
            {
                var mesh = model.Meshes[index];
                var count = mesh.Positions.Length;
                var stateId = Id();

                o.WriteLine( "\"DmeDag\"" );
                o.WriteLine( "{" );
                o.WriteLine( "\t\"id\" \"elementid\" \"" + dagIds[index] + "\"" );
                o.WriteLine( "\t\"name\" \"string\" \"" + mesh.Name + "\"" );
                Transform( "\t", mesh.Name, Vector3.zero, Quaternion.identity );
                o.WriteLine( "\t\"shape\" \"element\" \"" + meshIds[index] + "\"" );
                o.WriteLine( "\t\"visible\" \"bool\" \"1\"" );
                o.WriteLine( "}" );
                o.WriteLine();

                o.WriteLine( "\"DmeMesh\"" );
                o.WriteLine( "{" );
                o.WriteLine( "\t\"id\" \"elementid\" \"" + meshIds[index] + "\"" );
                o.WriteLine( "\t\"name\" \"string\" \"" + mesh.Name + "\"" );
                o.WriteLine( "\t\"visible\" \"bool\" \"1\"" );
                o.WriteLine( "\t\"currentState\" \"element\" \"" + stateId + "\"" );
                Elements( "\t", "baseStates", new List<string> { stateId } );

                if ( mesh.Morphs.Count > 0 )
                {
                    o.WriteLine( "\t\"deltaStates\" \"element_array\"" );
                    o.WriteLine( "\t[" );
                    for ( var m = 0; m < mesh.Morphs.Count; m++ )
                    {
                        var morph = mesh.Morphs[m];
                        var withNormals = Enumerable.Range( 0, morph.Indices.Length ).Where( i => morph.Normals[i].sqrMagnitude > 1e-10f ).ToArray();

                        o.WriteLine( "\t\t\"DmeVertexDeltaData\"" );
                        o.WriteLine( "\t\t{" );
                        o.WriteLine( "\t\t\t\"id\" \"elementid\" \"" + Id() + "\"" );
                        o.WriteLine( "\t\t\t\"name\" \"string\" \"" + morph.Name + "\"" );
                        o.WriteLine( "\t\t\t\"vertexFormat\" \"string_array\"" );
                        o.WriteLine( "\t\t\t[" );
                        o.WriteLine( "\t\t\t\t\"position$0\"" + ( withNormals.Length > 0 ? "," : "" ) );
                        if ( withNormals.Length > 0 ) o.WriteLine( "\t\t\t\t\"normal$0\"" );
                        o.WriteLine( "\t\t\t]" );
                        o.WriteLine( "\t\t\t\"jointCount\" \"int\" \"0\"" );
                        o.WriteLine( "\t\t\t\"flipVCoordinates\" \"bool\" \"1\"" );
                        o.WriteLine( "\t\t\t\"corrected\" \"bool\" \"1\"" );
                        Array( "\t\t\t", "position$0", "vector3_array", morph.Indices.Length, i => V( Coords.FilePosition( morph.Positions[i] ) ) );
                        Array( "\t\t\t", "position$0Indices", "int_array", morph.Indices.Length, i => morph.Indices[i].ToString( Invariant ) );
                        if ( withNormals.Length > 0 )
                        {
                            Array( "\t\t\t", "normal$0", "vector3_array", withNormals.Length, i => V( Coords.FileDirection( morph.Normals[withNormals[i]] ) ) );
                            Array( "\t\t\t", "normal$0Indices", "int_array", withNormals.Length, i => morph.Indices[withNormals[i]].ToString( Invariant ) );
                        }

                        o.WriteLine( "\t\t}" + ( m + 1 < mesh.Morphs.Count ? "," : "" ) );
                    }

                    o.WriteLine( "\t]" );
                }

                o.WriteLine( "\t\"faceSets\" \"element_array\"" );
                o.WriteLine( "\t[" );
                for ( var s = 0; s < mesh.SubMeshes.Count; s++ )
                {
                    var subMesh = mesh.SubMeshes[s];
                    var name = materialName( subMesh.Material );
                    var triangles = subMesh.Triangles;
                    o.WriteLine( "\t\t\"DmeFaceSet\"" );
                    o.WriteLine( "\t\t{" );
                    o.WriteLine( "\t\t\t\"id\" \"elementid\" \"" + Id() + "\"" );
                    o.WriteLine( "\t\t\t\"name\" \"string\" \"" + name + "\"" );
                    o.WriteLine( "\t\t\t\"faces\" \"int_array\"" );
                    o.WriteLine( "\t\t\t[" );
                    // Unity's triangles wind the other way round once the space is mirrored
                    for ( var t = 0; t + 2 < triangles.Length; t += 3 )
                    {
                        o.Write( "\t\t\t\t\"" );
                        o.Write( triangles[t].ToString( Invariant ) );
                        o.Write( "\",\"" );
                        o.Write( triangles[t + 2].ToString( Invariant ) );
                        o.Write( "\",\"" );
                        o.Write( triangles[t + 1].ToString( Invariant ) );
                        o.WriteLine( t + 5 < triangles.Length ? "\",\"-1\"," : "\",\"-1\"" );
                    }

                    o.WriteLine( "\t\t\t]" );
                    o.WriteLine( "\t\t\t\"material\" \"DmeMaterial\"" );
                    o.WriteLine( "\t\t\t{" );
                    o.WriteLine( "\t\t\t\t\"id\" \"elementid\" \"" + Id() + "\"" );
                    o.WriteLine( "\t\t\t\t\"name\" \"string\" \"" + name + "\"" );
                    o.WriteLine( "\t\t\t\t\"mtlName\" \"string\" \"" + name + "\"" );
                    o.WriteLine( "\t\t\t}" );
                    o.WriteLine( "\t\t}" + ( s + 1 < mesh.SubMeshes.Count ? "," : "" ) );
                }

                o.WriteLine( "\t]" );

                if ( mesh.Morphs.Count > 0 )
                {
                    Array( "\t", "deltaStateWeights", "vector2_array", mesh.Morphs.Count, i => "0 0" );
                    Array( "\t", "deltaStateWeightsLagged", "vector2_array", mesh.Morphs.Count, i => "0 0" );
                }

                o.WriteLine( "}" );
                o.WriteLine();

                // The bind state: one position, normal and texture coordinate per vertex, in the same order
                o.WriteLine( "\"DmeVertexData\"" );
                o.WriteLine( "{" );
                o.WriteLine( "\t\"id\" \"elementid\" \"" + stateId + "\"" );
                o.WriteLine( "\t\"name\" \"string\" \"bind\"" );
                o.WriteLine( "\t\"vertexFormat\" \"string_array\"" );
                o.WriteLine( "\t[" );
                o.WriteLine( "\t\t\"position$0\"," );
                o.WriteLine( "\t\t\"normal$0\"," );
                o.WriteLine( "\t\t\"texcoord$0\"," );
                o.WriteLine( "\t\t\"blendweights$0\"," );
                o.WriteLine( "\t\t\"blendindices$0\"" );
                o.WriteLine( "\t]" );
                o.WriteLine( "\t\"jointCount\" \"int\" \"" + mesh.Influences.ToString( Invariant ) + "\"" );
                o.WriteLine( "\t\"flipVCoordinates\" \"bool\" \"1\"" );
                Array( "\t", "position$0", "vector3_array", count, i => V( Coords.FilePosition( mesh.Positions[i] ) ) );
                Array( "\t", "position$0Indices", "int_array", count, i => i.ToString( Invariant ) );
                Array( "\t", "normal$0", "vector3_array", count, i => V( Coords.FileDirection( mesh.Normals[i] ) ) );
                Array( "\t", "normal$0Indices", "int_array", count, i => i.ToString( Invariant ) );
                Array( "\t", "texcoord$0", "vector2_array", count, i => F( mesh.Uvs[i].x ) + " " + F( mesh.Uvs[i].y ) );
                Array( "\t", "texcoord$0Indices", "int_array", count, i => i.ToString( Invariant ) );
                Array( "\t", "blendweights$0", "float_array", mesh.BoneWeights.Length, i => F( mesh.BoneWeights[i] ) );
                Array( "\t", "blendindices$0", "int_array", mesh.BoneIndices.Length, i => mesh.BoneIndices[i].ToString( Invariant ) );
                o.WriteLine( "}" );
                o.WriteLine();
            }

            private void Transform( string indent, string name, Vector3 position, Quaternion rotation )
            {
                o.WriteLine( indent + "\"transform\" \"DmeTransform\"" );
                o.WriteLine( indent + "{" );
                o.WriteLine( indent + "\t\"id\" \"elementid\" \"" + Id() + "\"" );
                o.WriteLine( indent + "\t\"name\" \"string\" \"" + name + "\"" );
                o.WriteLine( indent + "\t\"position\" \"vector3\" \"" + V( position ) + "\"" );
                o.WriteLine( indent + "\t\"orientation\" \"quaternion\" \"" + Q( rotation ) + "\"" );
                o.WriteLine( indent + "\t\"scale\" \"float\" \"1\"" );
                o.WriteLine( indent + "}" );
            }

            private void Elements( string indent, string name, List<string> ids )
            {
                o.WriteLine( indent + "\"" + name + "\" \"element_array\"" );
                o.WriteLine( indent + "[" );
                for ( var i = 0; i < ids.Count; i++ ) o.WriteLine( indent + "\t\"element\" \"" + ids[i] + "\"" + ( i + 1 < ids.Count ? "," : "" ) );
                o.WriteLine( indent + "]" );
            }

            private void Array( string indent, string name, string type, int count, Func<int, string> value )
            {
                o.WriteLine( indent + "\"" + name + "\" \"" + type + "\"" );
                o.WriteLine( indent + "[" );
                for ( var i = 0; i < count; i++ )
                {
                    o.Write( indent );
                    o.Write( "\t\"" );
                    o.Write( value( i ) );
                    o.WriteLine( i + 1 < count ? "\"," : "\"" );
                }

                o.WriteLine( indent + "]" );
            }
        }
    }
}
