using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace VRChatToSbox
{
    /// <summary>
    /// What the game needs beside the model: which bone is which, the view point, the lip sync and eyelid blend shapes,
    /// and the PhysBones with their colliders.
    ///
    /// The VRChat SDK's components are read by name, so the exporter compiles without the SDK. Points and directions are
    /// written in the model's space with the avatar at rest; the game turns them into each bone's own space.
    /// </summary>
    internal sealed class AvatarData
    {
        public const int CurveSamples = 8;

        public Component Descriptor;
        public readonly Dictionary<HumanBodyBones, Transform> Humanoid = new Dictionary<HumanBodyBones, Transform>();
        public Vector3 ViewPosition;
        public bool HasViewPosition;
        public SkinnedMeshRenderer VisemeMesh;
        public string[] VisemeShapes;
        public SkinnedMeshRenderer EyelidMesh;
        public string BlinkShape;
        public string LookUpShape;
        public string LookDownShape;
        public Transform LeftEye;
        public Transform RightEye;
        public readonly List<Component> PhysBones = new List<Component>();

        private static readonly string[] VisemeNames = { "sil", "PP", "FF", "TH", "DD", "kk", "CH", "SS", "nn", "RR", "aa", "E", "ih", "oh", "ou" };

        /// <summary>Reads the avatar's humanoid bones and its VRChat components.</summary>
        public static AvatarData Collect( GameObject avatar, ExportReport report )
        {
            var data = new AvatarData();

            var animator = avatar.GetComponent<Animator>();
            if ( animator != null && animator.isHuman )
            {
                for ( var bone = HumanBodyBones.Hips; bone < HumanBodyBones.LastBone; bone++ )
                {
                    var transform = animator.GetBoneTransform( bone );
                    if ( transform != null ) data.Humanoid[bone] = transform;
                }
            }

            if ( data.Humanoid.Count == 0 ) report.Warn( "The avatar has no humanoid rig: it is exported, but the game cannot animate it." );

            data.Descriptor = avatar.GetComponents<Component>().FirstOrDefault( c => c != null && c.GetType().Name == "VRCAvatarDescriptor" );
            if ( data.Descriptor != null ) data.ReadDescriptor( report );
            else report.Warn( "No VRC Avatar Descriptor on the avatar: the view point, visemes and eyelids are left out." );

            foreach ( var component in avatar.GetComponentsInChildren<Component>( true ) )
            {
                if ( component == null ) continue;
                if ( !IsActive( component ) ) continue;
                if ( HasBase( component, "VRCPhysBoneBase" ) ) data.PhysBones.Add( component );
            }

            return data;
        }

        private static bool IsActive( Component component )
        {
            if ( !component.gameObject.activeInHierarchy ) return false;
            return !( component is Behaviour behaviour ) || behaviour.enabled;
        }

        private static bool HasBase( Component component, string typeName )
        {
            for ( var type = component.GetType(); type != null; type = type.BaseType )
            {
                if ( type.Name == typeName ) return true;
            }

            return false;
        }

        private void ReadDescriptor( ExportReport report )
        {
            ViewPosition = Reflect.Get( Descriptor, "ViewPosition", Vector3.zero );
            HasViewPosition = ViewPosition != Vector3.zero;

            if ( Reflect.EnumName( Descriptor, "lipSync", "" ) == "VisemeBlendShape" )
            {
                VisemeMesh = Reflect.Get<SkinnedMeshRenderer>( Descriptor, "VisemeSkinnedMesh" );
                var shapes = Reflect.Get<string[]>( Descriptor, "VisemeBlendShapes" );
                if ( VisemeMesh != null && shapes != null && shapes.Length >= VisemeNames.Length ) VisemeShapes = shapes;
            }

            if ( VisemeShapes == null ) report.Info( "The avatar's lip sync is not set to viseme blend shapes: no lip sync is exported." );

            var eyeLook = Reflect.Get( Descriptor, "customEyeLookSettings" );
            if ( eyeLook == null || !Reflect.Get( Descriptor, "enableEyeLook", false ) ) return;

            LeftEye = Reflect.Get<Transform>( eyeLook, "leftEye" );
            RightEye = Reflect.Get<Transform>( eyeLook, "rightEye" );

            if ( Reflect.EnumName( eyeLook, "eyelidType", "" ) != "Blendshapes" ) return;
            EyelidMesh = Reflect.Get<SkinnedMeshRenderer>( eyeLook, "eyelidsSkinnedMesh" );
            var indices = Reflect.Get<int[]>( eyeLook, "eyelidsBlendshapes" );
            var mesh = EyelidMesh != null ? EyelidMesh.sharedMesh : null;
            if ( mesh == null || indices == null ) return;

            BlinkShape = ShapeName( mesh, indices, 0 );
            LookUpShape = ShapeName( mesh, indices, 1 );
            LookDownShape = ShapeName( mesh, indices, 2 );
        }

        private static string ShapeName( Mesh mesh, int[] indices, int slot )
        {
            if ( slot >= indices.Length ) return null;
            var index = indices[slot];
            return index >= 0 && index < mesh.blendShapeCount ? mesh.GetBlendShapeName( index ) : null;
        }

        /// <summary>The transforms that must be bones of the model whether a vertex follows them or not.</summary>
        public IEnumerable<Transform> RequiredBones()
        {
            foreach ( var bone in Humanoid.Values ) yield return bone;
            if ( LeftEye != null ) yield return LeftEye;
            if ( RightEye != null ) yield return RightEye;

            foreach ( var physBone in PhysBones )
            {
                var root = PhysBoneRoot( physBone );
                foreach ( var bone in Chain( root, Ignored( physBone ) ) ) yield return bone;
            }
        }

        /// <summary>The transforms a PhysBone leaves alone, with what hangs from them: its own list, and the chains of the other PhysBones.</summary>
        private HashSet<Transform> Ignored( Component physBone )
        {
            var ignored = new HashSet<Transform>( Reflect.List<Transform>( physBone, "ignoreTransforms" ) );
            if ( !Reflect.Get( physBone, "ignoreOtherPhysBones", true ) ) return ignored;

            var root = PhysBoneRoot( physBone );
            foreach ( var other in PhysBones )
            {
                if ( other == physBone ) continue;
                var otherRoot = PhysBoneRoot( other );
                if ( otherRoot != root && otherRoot.IsUnder( root ) ) ignored.Add( otherRoot );
            }

            return ignored;
        }

        private static Transform PhysBoneRoot( Component physBone )
        {
            var root = Reflect.Get<Transform>( physBone, "rootTransform" );
            return root != null ? root : physBone.transform;
        }

        private static IEnumerable<Transform> Chain( Transform root, HashSet<Transform> ignored )
        {
            if ( ignored.Contains( root ) ) yield break;
            yield return root;
            foreach ( Transform child in root )
            {
                foreach ( var bone in Chain( child, ignored ) ) yield return bone;
            }
        }

        private static string V( Vector3 v ) => Num.F( v.x ) + "," + Num.F( v.y ) + "," + Num.F( v.z );

        /// <summary>The avatar file's content: a game resource the s&amp;box project reads as JSON.</summary>
        // Avatars whose eyelids are animated by a controller do not name the blend shape in the descriptor
        private static readonly string[] BlinkNames = { "blink", "blinking", "vrc.blink", "eyes_closed", "eyesclosed", "eye_close", "eyeclose", "close_eyes", "まばたき" };

        private static string GuessBlink( ModelData model )
        {
            foreach ( var wanted in BlinkNames )
            {
                foreach ( var pair in model.MorphNames )
                {
                    if ( string.Equals( pair.Key, wanted, StringComparison.OrdinalIgnoreCase ) ) return model.MorphName( pair.Key );
                }
            }

            return null;
        }

        public string ToJson( ModelData model, string modelPath, string displayName, ExportReport report )
        {
            var json = new JsonText();
            json.Open();
            json.Value( "Model", modelPath );
            json.Value( "DisplayName", displayName );
            json.Value( "ExporterVersion", "0.1.0" );

            // The view point: where the avatar's eyes are, which sets the avatar's size in VR
            var view = ViewPosition;
            if ( !HasViewPosition )
            {
                if ( Humanoid.TryGetValue( HumanBodyBones.Head, out var head ) ) view = model.ToAvatar.MultiplyPoint3x4( head.position ) + new Vector3( 0f, 0.08f, 0.08f );
                else view = new Vector3( 0f, 1.5f, 0.1f );
            }

            json.Value( "ViewPosition", V( Coords.Position( view ) ) );

            json.OpenObject( "Bones" );
            foreach ( var pair in Humanoid.OrderBy( p => (int)p.Key ) )
            {
                var name = model.BoneName( pair.Value );
                if ( name != null ) json.Value( pair.Key.ToString(), name );
            }

            json.Close();

            // The rest pose of two bones as the model should hold them, so the game can tell a model that came out turned
            json.OpenObject( "RestPositions" );
            foreach ( var bone in new[] { HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.LeftHand, HumanBodyBones.RightFoot } )
            {
                if ( !Humanoid.TryGetValue( bone, out var transform ) || !model.BoneIndex.TryGetValue( transform, out var index ) ) continue;
                json.Value( bone.ToString(), V( Coords.Position( model.Bones[index].Position ) ) );
            }

            json.Close();

            json.Value( "LeftEye", model.BoneName( LeftEye ) ?? "" );
            json.Value( "RightEye", model.BoneName( RightEye ) ?? "" );

            var visemes = new List<string>();
            if ( VisemeShapes != null )
            {
                for ( var i = 0; i < VisemeNames.Length; i++ ) visemes.Add( model.MorphName( VisemeShapes[i] ) ?? "" );
                if ( visemes.All( string.IsNullOrEmpty ) )
                {
                    report.Warn( "None of the viseme blend shapes moves a vertex of an exported mesh: no lip sync." );
                    visemes.Clear();
                }
            }

            json.Strings( "Visemes", visemes );
            json.Value( "BlinkMorph", model.MorphName( BlinkShape ) ?? GuessBlink( model ) ?? "" );
            json.Value( "LookUpMorph", model.MorphName( LookUpShape ) ?? "" );
            json.Value( "LookDownMorph", model.MorphName( LookDownShape ) ?? "" );
            json.Strings( "Morphs", model.Anonymous ? model.AllMorphNames() : model.MorphNames.Values.OrderBy( n => n, StringComparer.Ordinal ).ToList() );

            var colliders = new List<Component>();
            json.OpenArray( "PhysBones" );
            for ( var i = 0; i < PhysBones.Count; i++ ) WritePhysBone( json, PhysBones[i], model.Anonymous ? "p" + i : PhysBones[i].name, model, colliders, report );
            json.Close();

            json.OpenArray( "Colliders" );
            for ( var i = 0; i < colliders.Count; i++ ) WriteCollider( json, colliders[i], model.Anonymous ? "c" + i : colliders[i].name, model );
            json.Close();

            json.Close();
            return json.ToString();
        }

        private static float WorldScale( Transform transform )
        {
            var scale = transform.lossyScale;
            return Mathf.Max( Mathf.Abs( scale.x ), Mathf.Abs( scale.y ), Mathf.Abs( scale.z ) );
        }

        private void WritePhysBone( JsonText json, Component physBone, string name, ModelData model, List<Component> colliders, ExportReport report )
        {
            var root = PhysBoneRoot( physBone );
            var rootName = model.BoneName( root );
            if ( rootName == null )
            {
                report.Warn( $"PhysBone '{physBone.name}': its root is not a bone of the model, it is left out." );
                return;
            }

            var ignored = Ignored( physBone );
            var chain = Chain( root, ignored ).Where( model.BoneIndex.ContainsKey ).ToList();
            var scale = WorldScale( root );

            json.OpenObject( null );
            json.Value( "Name", name );
            json.Value( "Root", rootName );
            json.Strings( "Ignore", ignored.Select( model.BoneName ).Where( n => n != null ).ToList() );
            json.Value( "Version", Reflect.EnumName( physBone, "version", "Version_1_0" ) == "Version_1_1" ? 1 : 0 );
            json.Value( "Advanced", Reflect.EnumName( physBone, "integrationType", "Simplified" ) == "Advanced" );
            json.Value( "MultiChild", Reflect.EnumName( physBone, "multiChildType", "Ignore" ) );

            // The tip added after each last bone, where the avatar stands at rest
            var endpoint = Reflect.Get( physBone, "endpointPosition", Vector3.zero );
            json.OpenObject( "Endpoints" );
            if ( endpoint != Vector3.zero )
            {
                foreach ( var bone in chain )
                {
                    var isLeaf = !bone.Cast<Transform>().Any( child => chain.Contains( child ) );
                    if ( !isLeaf ) continue;
                    var offset = model.ToAvatarRotation * bone.TransformVector( endpoint );
                    json.Value( model.BoneName( bone ), V( Coords.Position( offset ) ) );
                }
            }

            json.Close();

            Parameter( json, physBone, "Pull", "pull", 0.2f );
            Parameter( json, physBone, "Spring", "spring", 0.2f );
            Parameter( json, physBone, "Stiffness", "stiffness", 0.2f );
            Parameter( json, physBone, "Gravity", "gravity", 0f );
            Parameter( json, physBone, "GravityFalloff", "gravityFalloff", 0f );
            Parameter( json, physBone, "Immobile", "immobile", 0f );
            json.Value( "ImmobileWorld", Reflect.EnumName( physBone, "immobileType", "AllMotion" ) == "World" );

            json.Value( "Radius", Coords.Length( Reflect.Get( physBone, "radius", 0f ) * scale ) );
            json.Floats( "RadiusCurve", Num.Sample( Reflect.Get<AnimationCurve>( physBone, "radiusCurve" ), CurveSamples ) );

            json.Value( "LimitType", Reflect.EnumName( physBone, "limitType", "None" ) );
            Parameter( json, physBone, "MaxAngleX", "maxAngleX", 45f );
            Parameter( json, physBone, "MaxAngleZ", "maxAngleZ", 45f );
            json.Value( "LimitRotation", V( Reflect.Get( physBone, "limitRotation", Vector3.zero ) ) );

            var indices = new List<int>();
            if ( Reflect.EnumName( physBone, "allowCollision", "True" ) != "False" )
            {
                foreach ( var collider in Reflect.List<Component>( physBone, "colliders" ) )
                {
                    if ( !IsActive( collider ) ) continue;
                    var index = colliders.IndexOf( collider );
                    if ( index < 0 )
                    {
                        index = colliders.Count;
                        colliders.Add( collider );
                    }

                    indices.Add( index );
                }
            }

            json.Ints( "Colliders", indices );
            json.Close();
        }

        private static void Parameter( JsonText json, Component physBone, string name, string field, float fallback )
        {
            json.Value( name, Reflect.Get( physBone, field, fallback ) );
            json.Floats( name + "Curve", Num.Sample( Reflect.Get<AnimationCurve>( physBone, field + "Curve" ), CurveSamples ) );
        }

        private static void WriteCollider( JsonText json, Component collider, string name, ModelData model )
        {
            var root = Reflect.Get<Transform>( collider, "rootTransform" );
            if ( root == null ) root = collider.transform;
            var scale = WorldScale( root );
            var center = root.TransformPoint( Reflect.Get( collider, "position", Vector3.zero ) );
            var axis = root.rotation * Reflect.Get( collider, "rotation", Quaternion.identity ) * Vector3.up;
            var bone = model.NearestBone( root );

            json.OpenObject( null );
            json.Value( "Name", name );
            json.Value( "Bone", bone != null ? model.BoneName( bone ) : "" );
            json.Value( "Shape", Reflect.EnumName( collider, "shapeType", "Sphere" ) );
            json.Value( "Radius", Coords.Length( Reflect.Get( collider, "radius", 0.5f ) * scale ) );
            json.Value( "Height", Coords.Length( Reflect.Get( collider, "height", 2f ) * scale ) );
            json.Value( "Position", V( Coords.Position( model.ToAvatar.MultiplyPoint3x4( center ) ) ) );
            json.Value( "Axis", V( Coords.Direction( ( model.ToAvatarRotation * axis ).normalized ) ) );
            json.Value( "InsideBounds", Reflect.Get( collider, "insideBounds", false ) );
            json.Value( "BonesAsSpheres", Reflect.Get( collider, "bonesAsSpheres", false ) );
            json.Close();
        }
    }

    /// <summary>A small JSON writer: objects, arrays and plain values, indented.</summary>
    internal sealed class JsonText
    {
        private readonly StringBuilder text = new StringBuilder();
        private readonly Stack<char> closers = new Stack<char>();
        private readonly Stack<bool> first = new Stack<bool>();

        private void Begin( string name )
        {
            if ( first.Count > 0 )
            {
                if ( !first.Peek() ) text.Append( ',' );
                first.Pop();
                first.Push( false );
                text.Append( '\n' ).Append( '\t', closers.Count );
            }

            if ( name != null ) text.Append( Quote( name ) ).Append( ": " );
        }

        private static string Quote( string value )
        {
            var quoted = new StringBuilder( "\"" );
            foreach ( var c in value ?? "" )
            {
                if ( c == '"' || c == '\\' ) quoted.Append( '\\' ).Append( c );
                else if ( c == '\n' ) quoted.Append( "\\n" );
                else if ( c < 32 ) quoted.Append( ' ' );
                else quoted.Append( c );
            }

            return quoted.Append( '"' ).ToString();
        }

        public void Open() => OpenObject( null );

        public void OpenObject( string name )
        {
            Begin( name );
            text.Append( '{' );
            closers.Push( '}' );
            first.Push( true );
        }

        public void OpenArray( string name )
        {
            Begin( name );
            text.Append( '[' );
            closers.Push( ']' );
            first.Push( true );
        }

        public void Close()
        {
            var empty = first.Pop();
            var closer = closers.Pop();
            if ( !empty ) text.Append( '\n' ).Append( '\t', closers.Count );
            text.Append( closer );
        }

        public void Value( string name, string value ) { Begin( name ); text.Append( Quote( value ) ); }

        public void Value( string name, float value ) { Begin( name ); text.Append( Num.F( value ) ); }

        public void Value( string name, int value ) { Begin( name ); text.Append( value.ToString( CultureInfo.InvariantCulture ) ); }

        public void Value( string name, bool value ) { Begin( name ); text.Append( value ? "true" : "false" ); }

        public void Strings( string name, IList<string> values )
        {
            Begin( name );
            text.Append( '[' ).Append( string.Join( ", ", values.Select( Quote ) ) ).Append( ']' );
        }

        public void Floats( string name, IList<float> values )
        {
            Begin( name );
            if ( values == null ) text.Append( "null" );
            else text.Append( '[' ).Append( string.Join( ", ", values.Select( Num.F ) ) ).Append( ']' );
        }

        public void Ints( string name, IList<int> values )
        {
            Begin( name );
            text.Append( '[' ).Append( string.Join( ", ", values.Select( v => v.ToString( CultureInfo.InvariantCulture ) ) ) ).Append( ']' );
        }

        public override string ToString() => text.ToString() + "\n";
    }
}
