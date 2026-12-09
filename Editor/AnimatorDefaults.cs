using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace VRChatToSbox
{
    /// <summary>
    /// Puts the copy of the avatar in the state it has in VRChat when nothing is toggled: the FX controller is played for
    /// a few seconds with every parameter at its default, so objects, blend shapes and material slots that the avatar's
    /// toggles drive end where a fresh load of the avatar leaves them. Without it an avatar exports with every outfit
    /// that is merely enabled in the scene.
    /// </summary>
    internal static class AnimatorDefaults
    {
        private const float SimulatedSeconds = 6f;
        private const float Step = 0.1f;

        // What VRChat feeds an avatar standing still, seen by another player
        private static readonly Dictionary<string, float> BuiltIn = new Dictionary<string, float>( StringComparer.Ordinal )
        {
            { "IsLocal", 0f }, { "Viseme", 0f }, { "Voice", 0f }, { "GestureLeft", 0f }, { "GestureRight", 0f },
            { "GestureLeftWeight", 0f }, { "GestureRightWeight", 0f }, { "AngularY", 0f }, { "VelocityX", 0f },
            { "VelocityY", 0f }, { "VelocityZ", 0f }, { "VelocityMagnitude", 0f }, { "Upright", 1f }, { "Grounded", 1f },
            { "Seated", 0f }, { "AFK", 0f }, { "TrackingType", 3f }, { "VRMode", 1f }, { "MuteSelf", 0f },
            { "InStation", 0f }, { "Earmuffs", 0f }, { "IsOnFriendsList", 0f }, { "AvatarVersion", 3f },
            { "ScaleModified", 0f }, { "ScaleFactor", 1f }, { "ScaleFactorInverse", 1f }, { "EyeHeightAsPercent", 0.5f },
            { "IsAnimatorEnabled", 1f },
        };

        public static void Apply( GameObject avatar, ExportReport report )
        {
            var animator = avatar.GetComponent<Animator>();
            if ( animator == null ) return;

            var descriptorType = Reflect.FindType( "VRC.SDK3.Avatars.Components.VRCAvatarDescriptor" );
            var descriptor = descriptorType != null ? avatar.GetComponent( descriptorType ) : null;
            if ( descriptor == null ) return;

            var controller = FxController( descriptor );
            if ( controller == null ) return;

            // The pose must stay the one the model is exported in, whatever the controller holds
            var kept = new List<KeyValuePair<Transform, Pose>>();
            var scales = new List<Vector3>();
            Keep( avatar.transform, kept, scales );
            foreach ( HumanBodyBones bone in Enum.GetValues( typeof( HumanBodyBones ) ) )
            {
                if ( bone == HumanBodyBones.LastBone || !animator.isHuman ) continue;
                var transform = animator.GetBoneTransform( bone );
                if ( transform != null ) Keep( transform, kept, scales );
            }

            try
            {
                animator.enabled = true;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.runtimeAnimatorController = controller;
                animator.Rebind();

                var defaults = ExpressionDefaults( descriptor );
                var viewPosition = Reflect.Get<Vector3>( descriptor, "ViewPosition" );
                defaults["EyeHeightAsMeters"] = viewPosition.y;

                var set = 0;
                foreach ( var parameter in animator.parameters )
                {
                    if ( !defaults.TryGetValue( parameter.name, out var value ) && !BuiltIn.TryGetValue( parameter.name, out value ) ) continue;
                    switch ( parameter.type )
                    {
                        case AnimatorControllerParameterType.Bool: animator.SetBool( parameter.name, value != 0f ); break;
                        case AnimatorControllerParameterType.Int: animator.SetInteger( parameter.name, Mathf.RoundToInt( value ) ); break;
                        case AnimatorControllerParameterType.Float: animator.SetFloat( parameter.name, value ); break;
                        default: continue;
                    }

                    set++;
                }

                animator.Update( 0f );
                for ( var time = 0f; time < SimulatedSeconds; time += Step ) animator.Update( Step );

                report.Info( $"The FX controller '{controller.name}' was played to its resting state ({animator.layerCount} layers, {set} parameters at their default)." );
            }
            catch ( Exception e )
            {
                report.Warn( $"The avatar's default toggles could not be applied ({e.GetType().Name}: {e.Message}): it is exported as it is in the scene." );
            }

            for ( var i = 0; i < kept.Count; i++ )
            {
                var transform = kept[i].Key;
                if ( transform == null ) continue;
                transform.localPosition = kept[i].Value.position;
                transform.localRotation = kept[i].Value.rotation;
                transform.localScale = scales[i];
            }
        }

        private static void Keep( Transform transform, List<KeyValuePair<Transform, Pose>> kept, List<Vector3> scales )
        {
            kept.Add( new KeyValuePair<Transform, Pose>( transform, new Pose( transform.localPosition, transform.localRotation ) ) );
            scales.Add( transform.localScale );
        }

        private static RuntimeAnimatorController FxController( Component descriptor )
        {
            if ( !( Reflect.Get( descriptor, "baseAnimationLayers" ) is IEnumerable layers ) ) return null;
            foreach ( var layer in layers )
            {
                if ( layer == null || Reflect.EnumName( layer, "type", "" ) != "FX" ) continue;
                if ( Reflect.Get<bool>( layer, "isDefault" ) ) return null;
                return Reflect.Get( layer, "animatorController" ) as RuntimeAnimatorController;
            }

            return null;
        }

        private static Dictionary<string, float> ExpressionDefaults( Component descriptor )
        {
            var result = new Dictionary<string, float>( StringComparer.Ordinal );
            var asset = Reflect.Get( descriptor, "expressionParameters" ) as UnityEngine.Object;
            if ( asset == null ) return result;
            if ( !( Reflect.Get( asset, "parameters" ) is IEnumerable parameters ) ) return result;

            foreach ( var parameter in parameters )
            {
                if ( parameter == null ) continue;
                var name = Reflect.Get( parameter, "name" ) as string;
                if ( string.IsNullOrEmpty( name ) ) continue;
                result[name] = Reflect.Get<float>( parameter, "defaultValue" );
            }

            return result;
        }
    }
}
