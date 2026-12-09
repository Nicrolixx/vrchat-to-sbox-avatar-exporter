using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace VRChatToSbox
{
    /// <summary>
    /// Makes the copy of the avatar the export reads, and runs on it what VRChat runs before an upload: VRCFury, NDMF
    /// plugins and the other build hooks. The avatar in the scene is never touched.
    ///
    /// The tools are called through the VRChat SDK's own entry point, found by name: none of their code is part of
    /// this package.
    /// </summary>
    internal static class AvatarPreprocessor
    {
        // Components of tools that merge meshes, atlas textures or rewrite shaders: fine for an upload, not for a conversion
        private static readonly string[] OptimizerTypes =
        {
            "d4rkAvatarOptimizer",
            "Anatawa12.AvatarOptimizer",
            "dev.limitex",
            "net.rs64.TexTransTool",
        };

        public static bool HasVrcFury => Reflect.FindType( "VF.Model.VRCFury" ) != null || Reflect.FindType( "VF.VRCFuryBuilder" ) != null;

        public static bool HasNdmf => Reflect.FindType( "nadena.dev.ndmf.AvatarProcessor" ) != null;

        public static bool HasVrcSdk => Reflect.FindType( "VRC.SDKBase.Editor.BuildPipeline.VRCBuildPipelineCallbacks" ) != null;

        /// <summary>Which build tools an export would run, for the window.</summary>
        public static string Describe()
        {
            if ( HasVrcFury && HasVrcSdk ) return "VRCFury" + ( HasNdmf ? ", NDMF plugins" : "" ) + " and the VRChat build hooks";
            if ( HasNdmf ) return "NDMF plugins";
            return "none installed";
        }

        /// <summary>A copy of the avatar next to it, built like an upload would build it.</summary>
        public static GameObject Prepare( GameObject avatar, ExportSettings settings, ExportReport report )
        {
            var copy = UnityEngine.Object.Instantiate( avatar, avatar.transform.parent );
            // The build tools recognise a copy made for a build by this suffix
            copy.name = avatar.name + "(Clone)";
            copy.SetActive( true );
            copy.transform.SetPositionAndRotation( avatar.transform.position, avatar.transform.rotation );

            if ( !settings.RunBuildTools ) return copy;

            if ( !settings.RunOptimizers ) RemoveOptimizers( copy, report );

            try
            {
                if ( HasVrcFury && HasVrcSdk )
                {
                    // The same call the VRChat SDK makes on its own copy before an upload
                    var callbacks = Reflect.FindType( "VRC.SDKBase.Editor.BuildPipeline.VRCBuildPipelineCallbacks" );
                    var method = callbacks.GetMethod( "OnPreprocessAvatar", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof( GameObject ) }, null );
                    if ( method == null )
                    {
                        report.Warn( "The VRChat SDK's build entry point was not found: the avatar is exported as it is in the scene." );
                    }
                    else
                    {
                        var result = method.Invoke( null, new object[] { copy } );
                        if ( result is bool ok && !ok ) report.Warn( "A VRChat build tool reported a failure: check the console. The export continues with what was built." );
                        else report.Info( "VRCFury and the VRChat build hooks ran on the copy." );
                    }
                }
                else if ( HasNdmf )
                {
                    // Without VRCFury the full chain would only add Poiyomi's lock-on-upload, which rewrites project materials
                    var processor = Reflect.FindType( "nadena.dev.ndmf.AvatarProcessor" );
                    var method = processor.GetMethod( "ProcessAvatar", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof( GameObject ) }, null );
                    if ( method != null )
                    {
                        method.Invoke( null, new object[] { copy } );
                        report.Info( "NDMF plugins ran on the copy." );
                    }
                }
            }
            catch ( Exception e )
            {
                var inner = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
                report.Warn( $"The build tools stopped with an error ({inner.GetType().Name}: {inner.Message}). The export continues with what was built." );
            }

            // A build tool may have replaced the copy's root
            if ( copy == null ) report.Error( "The build tools destroyed the copy of the avatar." );
            return copy;
        }

        private static void RemoveOptimizers( GameObject copy, ExportReport report )
        {
            foreach ( var component in copy.GetComponentsInChildren<Component>( true ) )
            {
                if ( component == null ) continue;
                var name = component.GetType().FullName ?? "";
                if ( !OptimizerTypes.Any( t => name.IndexOf( t, StringComparison.OrdinalIgnoreCase ) >= 0 ) ) continue;
                report.Info( $"'{component.GetType().Name}' on '{component.name}' is skipped (optimizers are off)." );
                UnityEngine.Object.DestroyImmediate( component );
            }
        }
    }
}
