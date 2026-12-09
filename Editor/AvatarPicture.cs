using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace VRChatToSbox
{
    /// <summary>
    /// A picture of the avatar for a game's menus: the built copy, alone in front of a plain background, arms lowered.
    /// </summary>
    public static class AvatarPicture
    {
        /// <summary>The file next to an avatar exported into an s&amp;box project.</summary>
        public const string FileName = "thumbnail.png";

        /// <summary>Width and height, in pixels.</summary>
        public const int Size = 512;

        private const float FieldOfView = 20f;
        private const float ArmsFromVertical = 28f;
        private static readonly Color Background = new Color32( 46, 50, 58, 255 );

        /// <summary>
        /// The picture as a PNG file, or null when it could not be taken: an export goes on without it.
        /// </summary>
        /// <param name="avatar">The built copy of the avatar. It is not changed: a copy of it is photographed.</param>
        public static byte[] Take( GameObject avatar, ExportReport report )
        {
            PreviewRenderUtility preview = null;
            GameObject model = null;
            var baked = new List<Mesh>();
            Texture2D picture = null;

            try
            {
                preview = new PreviewRenderUtility();

                // The scene keeps the avatar's own copy and whatever stands around it: the picture has its own scene
                model = UnityEngine.Object.Instantiate( avatar );
                model.transform.SetPositionAndRotation( Vector3.zero, Quaternion.identity );
                preview.AddSingleGO( model );

                // The preview draws skinned meshes as they were skinned last, not as the bones now stand: the avatar is
                // photographed as a statue of its meshes, baked in the pose
                LowerArms( model );
                var statue = Statue( model, baked );
                preview.AddSingleGO( statue );
                model.SetActive( false );

                if ( !Measure( statue, out var bounds ) )
                {
                    report.Warn( "No picture of the avatar was taken: nothing of it is drawn." );
                    return null;
                }

                var up = Vector3.up;
                var toCamera = ( Quaternion.AngleAxis( -20f, up ) * Vector3.forward + up * 0.08f ).normalized;
                var rotation = Quaternion.LookRotation( -toCamera, up );
                Extents( bounds, rotation, out var halfWidth, out var halfHeight, out var halfDepth );

                var distance = Mathf.Max( halfWidth, halfHeight ) * 1.03f / Mathf.Tan( FieldOfView * 0.5f * Mathf.Deg2Rad ) + halfDepth;
                var camera = preview.camera;
                camera.transform.SetPositionAndRotation( bounds.center + toCamera * distance, rotation );
                camera.fieldOfView = FieldOfView;
                camera.nearClipPlane = Mathf.Max( 0.01f, distance - halfDepth * 2f - 0.5f );
                camera.farClipPlane = distance + halfDepth * 2f + 0.5f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Background;

                // One light from above the camera's shoulder, a weak one from the other side
                preview.lights[0].intensity = 1.1f;
                preview.lights[0].transform.rotation = Quaternion.LookRotation( -( toCamera + up * 0.6f + rotation * Vector3.right * 0.5f ).normalized, up );
                preview.lights[1].intensity = 0.35f;
                preview.lights[1].transform.rotation = Quaternion.LookRotation( -( toCamera - rotation * Vector3.right * 1.2f ).normalized, up );
                preview.ambientColor = new Color( 0.42f, 0.42f, 0.44f );

                preview.BeginStaticPreview( new Rect( 0, 0, Size, Size ) );
                preview.Render( false, false );
                picture = preview.EndStaticPreview();
                return picture != null ? picture.EncodeToPNG() : null;
            }
            catch ( Exception e )
            {
                report.Warn( $"No picture of the avatar was taken: {e.GetType().Name}: {e.Message}" );
                return null;
            }
            finally
            {
                if ( picture != null ) UnityEngine.Object.DestroyImmediate( picture );
                preview?.Cleanup();
                if ( model != null ) UnityEngine.Object.DestroyImmediate( model );
                foreach ( var mesh in baked ) UnityEngine.Object.DestroyImmediate( mesh );
            }
        }

        /// <summary>
        /// The same picture as a JPEG file, which is several times smaller: what an avatar server is sent.
        /// </summary>
        public static byte[] AsJpeg( byte[] png )
        {
            if ( png == null ) return null;

            var texture = new Texture2D( 2, 2, TextureFormat.RGB24, false );
            try
            {
                return texture.LoadImage( png ) ? texture.EncodeToJPG( 92 ) : null;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate( texture );
            }
        }

        // Avatars are made with the arms straight out, which is wide and says little of how it looks when worn
        private static void LowerArms( GameObject model )
        {
            var animator = model.GetComponent<Animator>();
            if ( animator == null || animator.avatar == null || !animator.avatar.isHuman ) return;

            // An Animator outside a playing scene answers no bone: they are found by the names the avatar maps. Clothes
            // can bring bones of the same name: the body's is the one that carries the most below it.
            var bones = new Dictionary<string, Transform>();
            foreach ( var child in model.GetComponentsInChildren<Transform>( true ) )
            {
                if ( !bones.TryGetValue( child.name, out var known ) || Carried( child ) > Carried( known ) ) bones[child.name] = child;
            }

            var human = animator.avatar.humanDescription.human;
            Transform Bone( string name )
            {
                foreach ( var bone in human )
                {
                    if ( bone.humanName == name ) return bones.TryGetValue( bone.boneName, out var found ) ? found : null;
                }

                return null;
            }

            Lower( Bone( "LeftUpperArm" ), Bone( "LeftLowerArm" ) );
            Lower( Bone( "RightUpperArm" ), Bone( "RightLowerArm" ) );
        }

        private static int Carried( Transform bone ) => bone.GetComponentsInChildren<Transform>( true ).Length;

        private static void Lower( Transform upper, Transform lower )
        {
            if ( upper == null || lower == null ) return;

            var direction = lower.position - upper.position;
            if ( direction.sqrMagnitude < 1e-8f ) return;

            var angle = Vector3.Angle( direction, Vector3.down );
            if ( angle <= ArmsFromVertical ) return;

            var target = Vector3.RotateTowards( direction, Vector3.down, ( angle - ArmsFromVertical ) * Mathf.Deg2Rad, 0f );
            upper.rotation = Quaternion.FromToRotation( direction, target ) * upper.rotation;
        }

        // Every mesh the avatar draws, as it stands now, as a plain mesh
        private static GameObject Statue( GameObject model, List<Mesh> baked )
        {
            var statue = new GameObject( "Avatar picture" ) { hideFlags = HideFlags.HideAndDontSave };

            foreach ( var renderer in model.GetComponentsInChildren<Renderer>( false ) )
            {
                if ( !renderer.enabled ) continue;

                Mesh mesh;
                if ( renderer is SkinnedMeshRenderer skinned )
                {
                    if ( skinned.sharedMesh == null ) continue;

                    mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                    baked.Add( mesh );
                    skinned.BakeMesh( mesh, true );
                    if ( mesh.vertexCount == 0 ) continue;
                }
                else if ( renderer is MeshRenderer )
                {
                    mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                    if ( mesh == null ) continue;
                }
                else continue;

                var part = new GameObject( renderer.name ) { hideFlags = HideFlags.HideAndDontSave };
                part.transform.SetParent( statue.transform, false );

                // A baked mesh carries its renderer's scale; a plain one keeps its own
                var scale = renderer is SkinnedMeshRenderer ? Vector3.one : renderer.transform.lossyScale;
                part.transform.SetPositionAndRotation( renderer.transform.position, renderer.transform.rotation );
                part.transform.localScale = scale;

                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                part.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            }

            return statue;
        }

        private static bool Measure( GameObject statue, out Bounds bounds )
        {
            bounds = default;
            var found = false;

            foreach ( var renderer in statue.GetComponentsInChildren<MeshRenderer>() )
            {
                if ( found ) bounds.Encapsulate( renderer.bounds );
                else bounds = renderer.bounds;

                found = true;
            }

            return found && bounds.size.sqrMagnitude > 1e-8f;
        }

        // Half of what the box covers across, up and along a camera turned like this
        private static void Extents( Bounds bounds, Quaternion rotation, out float halfWidth, out float halfHeight, out float halfDepth )
        {
            var right = rotation * Vector3.right;
            var up = rotation * Vector3.up;
            var forward = rotation * Vector3.forward;
            var extents = bounds.extents;

            halfWidth = Mathf.Abs( right.x ) * extents.x + Mathf.Abs( right.y ) * extents.y + Mathf.Abs( right.z ) * extents.z;
            halfHeight = Mathf.Abs( up.x ) * extents.x + Mathf.Abs( up.y ) * extents.y + Mathf.Abs( up.z ) * extents.z;
            halfDepth = Mathf.Abs( forward.x ) * extents.x + Mathf.Abs( forward.y ) * extents.y + Mathf.Abs( forward.z ) * extents.z;
        }
    }
}
