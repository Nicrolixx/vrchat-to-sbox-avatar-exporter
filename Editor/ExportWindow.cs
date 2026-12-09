using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace VRChatToSbox
{
    /// <summary>
    /// Tools > VRChat to s&amp;box > Export Avatar: pick the avatar, then either the s&amp;box project it is exported into or
    /// the avatar server it is uploaded to, and press Export.
    /// </summary>
    public sealed class ExportWindow : EditorWindow
    {
        private const string ProjectPref = "VRChatToSbox.SboxProject";
        private const string DestinationPref = "VRChatToSbox.Destination";
        private const string ServerPref = "VRChatToSbox.Server.Url";
        private const double PollEvery = 2.0;

        private static readonly int[] TextureSizes = { 512, 1024, 2048, 4096 };
        private static readonly string[] Destinations = { "s&box project", "Avatar server" };
        private static readonly string[] Visibilities = { "private", "public" };
        private static readonly string[] VisibilityLabels = { "Private: only you wear it", "Public: anyone who has its number wears it" };

        private GameObject avatar;
        private string project;
        private string avatarName;
        private bool runBuildTools = true;
        private bool runOptimizers;
        private bool exportBlendShapes = true;
        private bool applyDefaultToggles = true;
        private bool updateProjectFiles;
        private bool takePicture = true;
        private int maxTextureSize = 2048;
        private ExportReport report;
        private Vector2 scroll;

        private int destination;
        private string server;
        private string serverName;
        private int visibility;
        private AvatarServer.PendingLink pendingLink;
        private double nextPoll;
        private string serverMessage;
        private List<ServerAvatar> serverAvatars;
        private string serverAvatarsOf;
        private string serverAvatarId;

        [MenuItem( "Tools/VRChat to s&box/Export Avatar" )]
        public static void Open()
        {
            var window = GetWindow<ExportWindow>( false, "VRChat to s&box" );
            window.minSize = new Vector2( 420f, 460f );
            window.Show();
        }

        private void OnEnable()
        {
            project = EditorPrefs.GetString( ProjectPref, "" );
            destination = Mathf.Clamp( EditorPrefs.GetInt( DestinationPref, 0 ), 0, Destinations.Length - 1 );
            server = EditorPrefs.GetString( ServerPref, "" );
            if ( avatar == null ) PickFromSelection();
            EditorApplication.update += PollLink;
        }

        private void OnDisable()
        {
            EditorApplication.update -= PollLink;
        }

        private void OnSelectionChange()
        {
            if ( avatar == null && PickFromSelection() ) Repaint();
        }

        private static bool IsAvatarRoot( GameObject candidate )
        {
            return candidate.GetComponents<Component>().Any( c => c != null && c.GetType().Name == "VRCAvatarDescriptor" );
        }

        private bool PickFromSelection()
        {
            for ( var t = Selection.activeTransform; t != null; t = t.parent )
            {
                if ( !IsAvatarRoot( t.gameObject ) ) continue;
                SetAvatar( t.gameObject );
                return true;
            }

            return false;
        }

        private void SetAvatar( GameObject value )
        {
            avatar = value;
            avatarName = value != null ? AvatarExporter.CleanName( value.name ) : "";
            serverName = value != null ? value.name : "";
            serverAvatarsOf = null;
        }

        private void OnGUI()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField( "Avatar", EditorStyles.boldLabel );
            EditorGUI.BeginChangeCheck();
            var picked = (GameObject)EditorGUILayout.ObjectField( "Avatar in the scene", avatar, typeof( GameObject ), true );
            if ( EditorGUI.EndChangeCheck() ) SetAvatar( picked );

            if ( avatar != null && !avatar.scene.IsValid() ) EditorGUILayout.HelpBox( "Pick the avatar from the scene, not a prefab in the project.", MessageType.Warning );
            else if ( avatar != null && !IsAvatarRoot( avatar ) ) EditorGUILayout.HelpBox( "This object has no VRC Avatar Descriptor. It can be exported, without view point, visemes or eyelids.", MessageType.Info );

            EditorGUILayout.Space();
            EditorGUI.BeginChangeCheck();
            destination = GUILayout.Toolbar( destination, Destinations );
            if ( EditorGUI.EndChangeCheck() )
            {
                EditorPrefs.SetInt( DestinationPref, destination );
                report = null;
            }

            EditorGUILayout.Space();
            string assets;
            var ready = destination == 0 ? DrawProject( out assets ) : DrawServer( out assets );

            EditorGUILayout.Space();
            EditorGUILayout.LabelField( "Options", EditorStyles.boldLabel );
            runBuildTools = EditorGUILayout.ToggleLeft( new GUIContent( "Build the avatar like an upload (" + AvatarPreprocessor.Describe() + ")",
                "Runs VRCFury and the other VRChat build tools on a copy of the avatar, so what they add or merge is exported." ), runBuildTools );
            using ( new EditorGUI.DisabledScope( !runBuildTools ) )
            {
                runOptimizers = EditorGUILayout.ToggleLeft( new GUIContent( "Let avatar optimizers run",
                    "Optimizers merge meshes and rewrite shaders. Leave off so the Poiyomi materials can be converted." ), runOptimizers );
            }

            applyDefaultToggles = EditorGUILayout.ToggleLeft( new GUIContent( "Apply the avatar's default toggles",
                "Plays the FX controller to its resting state on the copy, so the outfit exported is the one the avatar loads with in VRChat. Off exports everything that is enabled in the scene." ), applyDefaultToggles );
            exportBlendShapes = EditorGUILayout.ToggleLeft( new GUIContent( "Export blend shapes", "Visemes, blinking and every other blend shape, as morphs." ), exportBlendShapes );
            takePicture = EditorGUILayout.ToggleLeft( new GUIContent( "Take a picture of the avatar",
                "A 512 pixel picture of the built avatar that a game shows in its menus. It is written next to the avatar, or sent to the avatar server with it." ), takePicture );
            maxTextureSize = EditorGUILayout.IntPopup( "Largest texture", maxTextureSize, TextureSizes.Select( s => s.ToString() ).ToArray(), TextureSizes );

            if ( destination == 0 )
            {
                updateProjectFiles = EditorGUILayout.ToggleLeft( new GUIContent( "Update the toon shader and avatar code in the project",
                    "Off, they are only copied when the project does not have them." ), updateProjectFiles );
            }

            EditorGUILayout.Space();
            using ( new EditorGUI.DisabledScope( avatar == null || !avatar.scene.IsValid() || !ready || EditorApplication.isPlaying ) )
            {
                if ( GUILayout.Button( destination == 0 ? "Export" : "Export and upload", GUILayout.Height( 32f ) ) ) Export( assets );
            }

            if ( EditorApplication.isPlaying ) EditorGUILayout.HelpBox( "Leave play mode to export.", MessageType.Info );
            DrawReport();
        }

        // ------------------------------------------------------------------------------------------------------------
        // Into an s&box project

        private bool DrawProject( out string assets )
        {
            avatarName = EditorGUILayout.TextField( new GUIContent( "Name in s&box", "Folder and file name: lower case letters, digits and underscores." ), avatarName );

            using ( new EditorGUILayout.HorizontalScope() )
            {
                EditorGUI.BeginChangeCheck();
                project = EditorGUILayout.TextField( "Project folder", project );
                if ( GUILayout.Button( "Browse", GUILayout.Width( 70f ) ) )
                {
                    var chosen = EditorUtility.OpenFolderPanel( "The s&box project's folder (it has a .sbproj file)", project, "" );
                    if ( !string.IsNullOrEmpty( chosen ) ) project = chosen;
                    GUI.FocusControl( null );
                }

                if ( EditorGUI.EndChangeCheck() ) EditorPrefs.SetString( ProjectPref, project );
            }

            assets = AvatarExporter.FindAssetsFolder( project );
            if ( assets == null ) EditorGUILayout.HelpBox( "Choose the folder of an s&box project: the one that holds its .sbproj file.", MessageType.Warning );
            else if ( !string.IsNullOrEmpty( avatarName ) ) EditorGUILayout.LabelField( " ", "Assets/avatars/" + AvatarExporter.CleanName( avatarName ) + "/", EditorStyles.miniLabel );

            return assets != null;
        }

        // ------------------------------------------------------------------------------------------------------------
        // To an avatar server

        private bool DrawServer( out string assets )
        {
            assets = null;

            EditorGUI.BeginChangeCheck();
            server = EditorGUILayout.TextField( new GUIContent( "Server address", "The avatar server the game uses: https://..." ), server );
            if ( EditorGUI.EndChangeCheck() )
            {
                EditorPrefs.SetString( ServerPref, server );
                pendingLink = null;
                serverMessage = null;
                serverAvatarsOf = null;
            }

            var url = AvatarServer.CleanUrl( server, out var problem );
            if ( url == null )
            {
                EditorGUILayout.HelpBox( problem ?? "Give the address of the avatar server the game uses. The avatar is sent there as one file; nothing is written into an s&box project.", problem != null ? MessageType.Warning : MessageType.Info );
                return false;
            }

            if ( AvatarServer.Token( url ) == null )
            {
                DrawLink( url );
                return false;
            }

            using ( new EditorGUILayout.HorizontalScope() )
            {
                var player = AvatarServer.LinkedPlayer( url );
                EditorGUILayout.LabelField( " ", player != 0 ? "Linked as Steam player " + player : "Linked", EditorStyles.miniLabel );
                if ( GUILayout.Button( "Unlink", GUILayout.Width( 70f ) ) )
                {
                    AvatarServer.Unlink( url );
                    serverAvatarsOf = null;
                    GUIUtility.ExitGUI();
                }
            }

            DrawTarget( url );
            serverName = EditorGUILayout.TextField( new GUIContent( "Name players see", "The avatar's name on the server." ), serverName );
            visibility = EditorGUILayout.Popup( "Who may wear it", visibility, VisibilityLabels );

            if ( !string.IsNullOrEmpty( serverMessage ) ) EditorGUILayout.HelpBox( serverMessage, MessageType.Warning );
            EditorGUILayout.HelpBox( "Only upload what you may share: an avatar or an asset you bought usually comes with a licence that says where it can go.", MessageType.None );
            return true;
        }

        // Unity shows a code, the player types it in the game: the exporter never sees a Steam account
        private void DrawLink( string url )
        {
            if ( pendingLink != null && pendingLink.Url == url )
            {
                EditorGUILayout.HelpBox( "In the game, open the console and give this code to the command that links the exporter. This window notices by itself.", MessageType.Info );
                var style = new GUIStyle( EditorStyles.boldLabel ) { fontSize = 26, alignment = TextAnchor.MiddleCenter };
                EditorGUILayout.SelectableLabel( pendingLink.Code, style, GUILayout.Height( 40f ) );

                using ( new EditorGUILayout.HorizontalScope() )
                {
                    if ( GUILayout.Button( "Copy the code" ) ) EditorGUIUtility.systemCopyBuffer = pendingLink.Code;
                    if ( GUILayout.Button( "Cancel" ) ) pendingLink = null;
                }

                return;
            }

            if ( !string.IsNullOrEmpty( serverMessage ) ) EditorGUILayout.HelpBox( serverMessage, MessageType.Warning );
            EditorGUILayout.HelpBox( "This Unity is not linked to your account on that server yet. Linking lets it upload avatars as you, and nothing else.", MessageType.Info );

            if ( !GUILayout.Button( "Link this Unity to my account" ) ) return;

            try
            {
                pendingLink = AvatarServer.StartLink( url );
                nextPoll = EditorApplication.timeSinceStartup + PollEvery;
                serverMessage = null;
            }
            catch ( AvatarServerException e )
            {
                serverMessage = e.Message;
            }

            GUIUtility.ExitGUI();
        }

        private void PollLink()
        {
            if ( pendingLink == null || EditorApplication.timeSinceStartup < nextPoll ) return;
            nextPoll = EditorApplication.timeSinceStartup + PollEvery;

            try
            {
                if ( !AvatarServer.FinishLink( pendingLink ) ) return;

                pendingLink = null;
                serverMessage = null;
                serverAvatarsOf = null;
            }
            catch ( AvatarServerException e )
            {
                pendingLink = null;
                serverMessage = e.Message;
            }

            Repaint();
        }

        // Which avatar of the server this export becomes: a new one, or the next version of one the player has
        private void DrawTarget( string url )
        {
            var key = url + "|" + avatarName;
            if ( serverAvatarsOf != key )
            {
                serverAvatarsOf = key;
                serverAvatars = null;
                serverMessage = null;

                try
                {
                    serverAvatars = AvatarServer.Mine( url );
                    var remembered = AvatarServer.RememberedAvatar( url, AvatarExporter.CleanName( avatarName ) );
                    serverAvatarId = serverAvatars.Any( a => a.id == remembered ) ? remembered : null;

                    var current = serverAvatars.FirstOrDefault( a => a.id == serverAvatarId );
                    if ( current != null ) visibility = Mathf.Max( 0, Array.IndexOf( Visibilities, current.visibility ) );
                }
                catch ( AvatarServerException e )
                {
                    serverMessage = e.Message;
                    if ( e.Code == "no_session" ) AvatarServer.Unlink( url );
                }
            }

            var avatars = serverAvatars ?? new List<ServerAvatar>();
            var labels = new[] { "A new avatar" }.Concat( avatars.Select( a => $"Replace '{a.name}' (version {a.version}, {a.id})" + ( a.disabled ? " - taken down" : "" ) ) ).ToArray();
            var index = Mathf.Max( 0, avatars.FindIndex( a => a.id == serverAvatarId ) + 1 );

            using ( new EditorGUILayout.HorizontalScope() )
            {
                EditorGUI.BeginChangeCheck();
                index = EditorGUILayout.Popup( "Upload as", index, labels );
                if ( EditorGUI.EndChangeCheck() )
                {
                    serverAvatarId = index == 0 ? null : avatars[index - 1].id;
                    if ( index > 0 ) visibility = Mathf.Max( 0, Array.IndexOf( Visibilities, avatars[index - 1].visibility ) );
                }

                if ( GUILayout.Button( "Refresh", GUILayout.Width( 70f ) ) ) serverAvatarsOf = null;
            }
        }

        // ------------------------------------------------------------------------------------------------------------

        private void Export( string assets )
        {
            var settings = new ExportSettings
            {
                Avatar = avatar,
                SboxAssetsFolder = assets,
                AvatarName = avatarName,
                RunBuildTools = runBuildTools,
                RunOptimizers = runOptimizers,
                ExportBlendShapes = exportBlendShapes,
                ApplyDefaultToggles = applyDefaultToggles,
                MaxTextureSize = maxTextureSize,
                UpdateProjectFiles = updateProjectFiles,
                TakePicture = takePicture,
            };

            if ( destination == 1 )
            {
                settings.ServerUrl = server;
                settings.ServerAvatarId = serverAvatarId;
                settings.ServerVisibility = Visibilities[visibility];
                settings.ServerName = serverName;
            }

            report = AvatarExporter.Export( settings );
            serverAvatarsOf = null;
            GUIUtility.ExitGUI();
        }

        private void DrawReport()
        {
            if ( report == null ) return;

            EditorGUILayout.Space();
            if ( report.Success && report.Uploaded != null )
            {
                EditorGUILayout.HelpBox( $"Uploaded. In the game, wear it with its number: {report.Uploaded.id}", MessageType.Info );
                if ( GUILayout.Button( "Copy the number" ) ) EditorGUIUtility.systemCopyBuffer = report.Uploaded.id;
            }
            else if ( report.Success )
            {
                EditorGUILayout.HelpBox( "Exported. Open the s&box project: the editor compiles the model and its materials.", MessageType.Info );
                if ( GUILayout.Button( "Show the folder" ) && Directory.Exists( report.OutputFolder ) ) EditorUtility.RevealInFinder( report.OutputFolder );
            }
            else
            {
                EditorGUILayout.HelpBox( "The export failed.", MessageType.Error );
            }

            scroll = EditorGUILayout.BeginScrollView( scroll );
            foreach ( var line in report.Errors ) EditorGUILayout.HelpBox( line, MessageType.Error );
            foreach ( var line in report.Warnings ) EditorGUILayout.HelpBox( line, MessageType.Warning );
            foreach ( var line in report.Infos ) EditorGUILayout.LabelField( line, EditorStyles.wordWrappedMiniLabel );
            EditorGUILayout.EndScrollView();
        }
    }
}
