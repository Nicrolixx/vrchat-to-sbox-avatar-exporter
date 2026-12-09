using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace VRChatToSbox
{
    /// <summary>
    /// The export from start to end: copy the avatar, build it like an upload, then write its model, materials, textures
    /// and avatar file into the s&amp;box project.
    /// </summary>
    public static class AvatarExporter
    {
        public const string AvatarExtension = ".vrcav";

        /// <summary>A folder and file name the engine takes: lower case letters, digits and underscores.</summary>
        public static string CleanName( string name )
        {
            return NameTable.Clean( name, "avatar" ).ToLowerInvariant();
        }

        /// <summary>The Assets folder of an s&amp;box project, from the project's folder, its .sbproj or the Assets folder itself.</summary>
        public static string FindAssetsFolder( string path )
        {
            if ( string.IsNullOrEmpty( path ) ) return null;
            if ( File.Exists( path ) ) path = Path.GetDirectoryName( path );
            if ( !Directory.Exists( path ) ) return null;
            if ( Directory.GetFiles( path, "*.sbproj" ).Length > 0 ) return Path.Combine( path, "Assets" );

            var parent = Path.GetDirectoryName( path.TrimEnd( '/', '\\' ) );
            var isAssets = string.Equals( Path.GetFileName( path.TrimEnd( '/', '\\' ) ), "Assets", StringComparison.OrdinalIgnoreCase );
            if ( isAssets && parent != null && Directory.GetFiles( parent, "*.sbproj" ).Length > 0 ) return path;
            return null;
        }

        public static ExportReport Export( ExportSettings settings )
        {
            var report = new ExportReport();
            if ( settings.Avatar == null ) report.Error( "No avatar to export." );
            if ( string.IsNullOrEmpty( settings.SboxAssetsFolder ) || !Directory.Exists( Path.GetDirectoryName( settings.SboxAssetsFolder.TrimEnd( '/', '\\' ) ) ) )
            {
                report.Error( "The s&box project's Assets folder was not found." );
            }

            if ( report.Errors.Count > 0 ) return report;

            var name = CleanName( string.IsNullOrEmpty( settings.AvatarName ) ? settings.Avatar.name : settings.AvatarName );
            settings.AvatarName = name;
            var relative = settings.RelativeFolder;
            var folder = Path.Combine( settings.SboxAssetsFolder, "avatars", name );
            report.OutputFolder = folder;

            GameObject copy = null;
            try
            {
                Progress( "Building the avatar like an upload", 0.05f );
                copy = AvatarPreprocessor.Prepare( settings.Avatar, settings, report );
                if ( copy == null ) return report;

                if ( settings.ApplyDefaultToggles ) AnimatorDefaults.Apply( copy, report );

                Progress( "Reading the avatar", 0.3f );
                var data = AvatarData.Collect( copy, report );
                var model = ModelBuilder.Build( copy, data.RequiredBones(), settings, report );
                if ( model.Meshes.Count == 0 )
                {
                    report.Error( "Nothing to export: no mesh with a material." );
                    return report;
                }

                ClearPreviousExport( folder, name );
                Directory.CreateDirectory( folder );

                Progress( "Converting the materials", 0.45f );
                var materials = WriteMaterials( model, settings, folder, relative, report );

                Progress( "Writing the model", 0.75f );
                DmxWriter.Write( Path.Combine( folder, name + ".dmx" ), model, material => materials[material] );

                var visemes = data.VisemeShapes?.Take( VmdlWriter.VisemeFrames.Length ).Select( shape => model.MorphName( shape ) ?? "" ).ToList();
                if ( visemes != null && visemes.All( string.IsNullOrEmpty ) ) visemes = null;
                var remaps = materials.Values.Distinct().OrderBy( n => n, StringComparer.Ordinal )
                    .Select( n => new KeyValuePair<string, string>( n, relative + "/materials/" + n + ".vmat" ) ).ToList();
                WriteText( Path.Combine( folder, name + ".vmdl" ), VmdlWriter.Build( relative + "/" + name + ".dmx", remaps, visemes ) );

                WriteText( Path.Combine( folder, name + AvatarExtension ), data.ToJson( model, relative + "/" + name + ".vmdl", settings.Avatar.name, report ) );

                Progress( "Finishing", 0.95f );
                InstallProjectFiles( settings, report );

                foreach ( var mesh in model.Meshes.OrderByDescending( m => m.Positions.Length ) )
                {
                    report.Info( $"Mesh '{mesh.Name}': {mesh.Positions.Length} vertices, {mesh.Morphs.Count} blend shapes." );
                }

                report.Info( $"Exported '{settings.Avatar.name}': {model.Meshes.Count} meshes, {model.VertexCount} vertices, {model.TriangleCount} triangles, " +
                    $"{model.Bones.Count} bones, {model.MorphNames.Count} blend shapes, {materials.Values.Distinct().Count()} materials, " +
                    $"{data.PhysBones.Count} PhysBones." );
                if ( model.Bones.Count > 255 ) report.Warn( $"The avatar has {model.Bones.Count} bones. It is a lot for one model: remove what the avatar does not need if it does not compile." );
                report.Success = report.Errors.Count == 0;
            }
            catch ( Exception e )
            {
                report.Error( $"The export stopped: {e.GetType().Name}: {e.Message}" );
                Debug.LogException( e );
            }
            finally
            {
                if ( copy != null ) UnityEngine.Object.DestroyImmediate( copy );
                EditorUtility.ClearProgressBar();
            }

            return report;
        }

        private static void Progress( string text, float amount )
        {
            if ( !Application.isBatchMode ) EditorUtility.DisplayProgressBar( "VRChat to s&box avatar export", text, amount );
        }

        private static void WriteText( string path, string text )
        {
            File.WriteAllText( path, text, new UTF8Encoding( false ) );
        }

        // What an earlier export of the same avatar left: only inside a folder this exporter made
        private static void ClearPreviousExport( string folder, string name )
        {
            if ( !File.Exists( Path.Combine( folder, name + AvatarExtension ) ) ) return;
            foreach ( var sub in new[] { "materials", "textures" } )
            {
                var path = Path.Combine( folder, sub );
                if ( Directory.Exists( path ) ) Directory.Delete( path, true );
            }
        }

        private static Dictionary<Material, string> WriteMaterials( ModelData model, ExportSettings settings, string folder, string relative, ExportReport report )
        {
            var textures = new TextureExporter( Path.Combine( folder, "textures" ), relative + "/textures", settings.MaxTextureSize, report );
            var names = new NameTable();
            var result = new Dictionary<Material, string>();
            var withMorphs = new HashSet<Material>();
            var ordered = new List<Material>();

            foreach ( var mesh in model.Meshes )
            {
                foreach ( var subMesh in mesh.SubMeshes )
                {
                    if ( mesh.Morphs.Count > 0 ) withMorphs.Add( subMesh.Material );
                    if ( result.ContainsKey( subMesh.Material ) ) continue;
                    result[subMesh.Material] = names.Unique( subMesh.Material.name, "material" ).ToLowerInvariant();
                    ordered.Add( subMesh.Material );
                }
            }

            var materialFolder = Path.Combine( folder, "materials" );
            Directory.CreateDirectory( materialFolder );
            for ( var i = 0; i < ordered.Count; i++ )
            {
                var material = ordered[i];
                Progress( "Converting " + material.name, 0.45f + 0.3f * i / ordered.Count );
                var vmat = MaterialConverter.Convert( material, textures, withMorphs.Contains( material ), report );
                WriteText( Path.Combine( materialFolder, result[material] + ".vmat" ), vmat.Build() );
            }

            return result;
        }

        /// <summary>
        /// The package's folder of files for the s&amp;box project. Each file carries a .txt suffix, so Unity imports it as
        /// text and does not try to compile s&amp;box code or an s&amp;box shader; the suffix is dropped when the file is
        /// installed. Works for a package in Packages/ and for one imported into Assets/ from a .unitypackage.
        /// </summary>
        public static string ProjectFilesFolder()
        {
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly( typeof( AvatarExporter ).Assembly );
            if ( package != null ) return Path.Combine( package.resolvedPath, ProjectFilesName );

            var script = AssetDatabase.FindAssets( "t:Script AvatarExporter" ).Select( AssetDatabase.GUIDToAssetPath )
                .FirstOrDefault( p => p.EndsWith( "/Editor/AvatarExporter.cs", StringComparison.Ordinal ) );
            return script != null ? Path.Combine( Path.GetDirectoryName( Path.GetDirectoryName( script ) ), ProjectFilesName ) : null;
        }

        private const string ProjectFilesName = "Sbox";
        private const string ProjectFileSuffix = ".txt";

        // The toon shader the materials use, and the avatar code, for a project that does not have them yet
        private static void InstallProjectFiles( ExportSettings settings, ExportReport report )
        {
            var source = ProjectFilesFolder();
            if ( source == null || !Directory.Exists( source ) )
            {
                report.Warn( "The package's Sbox folder was not found: copy the VRC Toon shader into the s&box project by hand." );
                return;
            }

            var project = Path.GetDirectoryName( settings.SboxAssetsFolder.TrimEnd( '/', '\\' ) );
            foreach ( var file in Directory.GetFiles( source, "*" + ProjectFileSuffix, SearchOption.AllDirectories ) )
            {
                var relative = file.Substring( source.Length ).TrimStart( '/', '\\' );
                var target = Path.Combine( project, relative.Substring( 0, relative.Length - ProjectFileSuffix.Length ) );
                if ( File.Exists( target ) && !settings.UpdateProjectFiles ) continue;
                if ( File.Exists( target ) && File.ReadAllText( target ) == File.ReadAllText( file ) ) continue;
                Directory.CreateDirectory( Path.GetDirectoryName( target ) );
                File.Copy( file, target, true );
                report.Info( "Installed " + target.Substring( project.Length + 1 ).Replace( '\\', '/' ) + " in the s&box project." );
            }
        }
    }
}
