using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace VRChatToSbox
{
    /// <summary>
    /// Tools > VRChat to s&amp;box > Export Avatar: pick the avatar and the s&amp;box project, press Export.
    /// </summary>
    public sealed class ExportWindow : EditorWindow
    {
        private const string ProjectPref = "VRChatToSbox.SboxProject";
        private static readonly int[] TextureSizes = { 512, 1024, 2048, 4096 };

        private GameObject avatar;
        private string project;
        private string avatarName;
        private bool runBuildTools = true;
        private bool runOptimizers;
        private bool exportBlendShapes = true;
        private bool applyDefaultToggles = true;
        private bool updateProjectFiles;
        private int maxTextureSize = 2048;
        private ExportReport report;
        private Vector2 scroll;

        [MenuItem( "Tools/VRChat to s&box/Export Avatar" )]
        public static void Open()
        {
            var window = GetWindow<ExportWindow>( false, "VRChat to s&box" );
            window.minSize = new Vector2( 420f, 420f );
            window.Show();
        }

        private void OnEnable()
        {
            project = EditorPrefs.GetString( ProjectPref, "" );
            if ( avatar == null ) PickFromSelection();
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

            avatarName = EditorGUILayout.TextField( new GUIContent( "Name in s&box", "Folder and file name: lower case letters, digits and underscores." ), avatarName );

            EditorGUILayout.Space();
            EditorGUILayout.LabelField( "s&box project", EditorStyles.boldLabel );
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

            var assets = AvatarExporter.FindAssetsFolder( project );
            if ( assets == null ) EditorGUILayout.HelpBox( "Choose the folder of an s&box project: the one that holds its .sbproj file.", MessageType.Warning );
            else if ( !string.IsNullOrEmpty( avatarName ) ) EditorGUILayout.LabelField( " ", "Assets/avatars/" + AvatarExporter.CleanName( avatarName ) + "/", EditorStyles.miniLabel );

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
            maxTextureSize = EditorGUILayout.IntPopup( "Largest texture", maxTextureSize, TextureSizes.Select( s => s.ToString() ).ToArray(), TextureSizes );
            updateProjectFiles = EditorGUILayout.ToggleLeft( new GUIContent( "Update the toon shader and avatar code in the project",
                "Off, they are only copied when the project does not have them." ), updateProjectFiles );

            EditorGUILayout.Space();
            using ( new EditorGUI.DisabledScope( avatar == null || !avatar.scene.IsValid() || assets == null || EditorApplication.isPlaying ) )
            {
                if ( GUILayout.Button( "Export", GUILayout.Height( 32f ) ) ) Export( assets );
            }

            if ( EditorApplication.isPlaying ) EditorGUILayout.HelpBox( "Leave play mode to export.", MessageType.Info );
            DrawReport();
        }

        private void Export( string assets )
        {
            report = AvatarExporter.Export( new ExportSettings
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
            } );
            GUIUtility.ExitGUI();
        }

        private void DrawReport()
        {
            if ( report == null ) return;

            EditorGUILayout.Space();
            if ( report.Success )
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
