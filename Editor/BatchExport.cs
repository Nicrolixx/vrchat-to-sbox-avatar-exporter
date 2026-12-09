using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VRChatToSbox
{
    /// <summary>
    /// Runs an export from the command line:
    ///
    /// Unity.exe -batchmode -projectPath &lt;project&gt; -executeMethod VRChatToSbox.BatchExport.Run
    ///     -avatarScene Assets/Scene.unity -avatarObject "Avatar name" -avatarOut &lt;s&amp;box project or its Assets folder&gt;
    ///     [-avatarName name] [-avatarReport report.txt] [-avatarNoBuild] [-avatarNoToggles] [-avatarOptimizers] [-avatarMaxTexture 2048]
    ///     [-avatarNoPicture]
    ///
    /// With -avatarBundle &lt;file&gt; in place of -avatarOut, the avatar is written as one bundle for an avatar server.
    /// With -avatarServer &lt;address&gt; it is sent there, as the player the export window linked this Unity as or with the
    /// token of the VRCHAT_TO_SBOX_SERVER_TOKEN environment variable:
    ///     [-avatarServerAvatar number of the avatar to replace, or "new"] [-avatarVisibility private|public] [-avatarServerName "name players see"]
    ///
    /// Do not pass -nographics: the textures are read through the graphics device.
    /// </summary>
    public static class BatchExport
    {
        private static string Argument( string name )
        {
            var arguments = Environment.GetCommandLineArgs();
            var index = Array.IndexOf( arguments, name );
            return index >= 0 && index + 1 < arguments.Length ? arguments[index + 1] : null;
        }

        private static bool Flag( string name ) => Environment.GetCommandLineArgs().Contains( name );

        public static void Run()
        {
            var report = new ExportReport();
            try
            {
                report = Export();
            }
            catch ( Exception e )
            {
                report.Error( e.ToString() );
            }

            var text = new StringBuilder();
            text.AppendLine( report.Success ? "SUCCESS" : "FAILED" );
            text.AppendLine( "Output: " + report.OutputFolder );
            foreach ( var line in report.Errors ) text.AppendLine( "ERROR " + line );
            foreach ( var line in report.Warnings ) text.AppendLine( "WARN  " + line );
            foreach ( var line in report.Infos ) text.AppendLine( "INFO  " + line );

            var path = Argument( "-avatarReport" );
            if ( !string.IsNullOrEmpty( path ) ) File.WriteAllText( path, text.ToString() );
            Debug.Log( "[Avatar export] " + text );
            EditorApplication.Exit( report.Success ? 0 : 1 );
        }

        private static ExportReport Export()
        {
            var report = new ExportReport();
            var scene = Argument( "-avatarScene" );
            if ( !string.IsNullOrEmpty( scene ) ) EditorSceneManager.OpenScene( scene, OpenSceneMode.Single );

            var avatarName = Argument( "-avatarObject" );
            var avatar = SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany( root => root.GetComponentsInChildren<Transform>( true ) )
                .Select( t => t.gameObject )
                .FirstOrDefault( go => go.name == avatarName );
            if ( avatar == null )
            {
                var avatars = SceneManager.GetActiveScene().GetRootGameObjects()
                    .SelectMany( root => root.GetComponentsInChildren<Component>( true ) )
                    .Where( c => c != null && c.GetType().Name == "VRCAvatarDescriptor" )
                    .Select( c => "'" + c.gameObject.name + "'" + ( c.gameObject.activeInHierarchy ? "" : " (inactive)" ) );
                report.Error( $"No object named '{avatarName}' in the scene. Avatars found: {string.Join( ", ", avatars )}" );
                return report;
            }

            var bundlePath = Argument( "-avatarBundle" );
            var server = Argument( "-avatarServer" );
            var assets = AvatarExporter.FindAssetsFolder( Argument( "-avatarOut" ) );
            if ( assets == null && string.IsNullOrEmpty( bundlePath ) && string.IsNullOrEmpty( server ) )
            {
                report.Error( "-avatarOut is not an s&box project (a folder with a .sbproj file) or its Assets folder." );
                return report;
            }

            var settings = new ExportSettings
            {
                Avatar = avatar,
                SboxAssetsFolder = assets,
                AvatarName = Argument( "-avatarName" ) ?? avatar.name,
                RunBuildTools = !Flag( "-avatarNoBuild" ),
                RunOptimizers = Flag( "-avatarOptimizers" ),
                ApplyDefaultToggles = !Flag( "-avatarNoToggles" ),
                UpdateProjectFiles = Flag( "-avatarUpdateProjectFiles" ),
                TakePicture = !Flag( "-avatarNoPicture" ),
                BundlePath = bundlePath,
                ServerUrl = server,
                ServerAvatarId = Argument( "-avatarServerAvatar" ),
                ServerVisibility = Argument( "-avatarVisibility" ),
                ServerName = Argument( "-avatarServerName" ),
            };

            // Exporting the same avatar again updates it on the server, unless told otherwise
            if ( settings.ServerAvatarId == "new" ) settings.ServerAvatarId = null;
            else if ( !string.IsNullOrEmpty( server ) && string.IsNullOrEmpty( settings.ServerAvatarId ) && AvatarServer.CleanUrl( server, out _ ) is string url )
            {
                settings.ServerAvatarId = AvatarServer.RememberedAvatar( url, AvatarExporter.CleanName( settings.AvatarName ) );
                settings.ServerAvatarIsRemembered = settings.ServerAvatarId != null;
            }

            if ( int.TryParse( Argument( "-avatarMaxTexture" ), out var maxTexture ) ) settings.MaxTextureSize = maxTexture;
            return AvatarExporter.Export( settings );
        }
    }
}
