using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace VRChatToSbox
{
    /// <summary>
    /// A material's values as they are saved in the asset, whatever shader it uses now.
    ///
    /// A Poiyomi material locked for upload runs on a generated shader that keeps only the properties tagged as animated,
    /// some of them renamed with a suffix. The values the author set are still saved in the material, so they are read from
    /// there, and the defaults come from the shader the material was locked from.
    /// </summary>
    internal sealed class MaterialProps
    {
        private struct TextureSlot
        {
            public Texture Texture;
            public Vector2 Scale;
            public Vector2 Offset;
        }

        private readonly Dictionary<string, float> floats = new Dictionary<string, float>();
        private readonly Dictionary<string, Color> colors = new Dictionary<string, Color>();
        private readonly Dictionary<string, TextureSlot> textures = new Dictionary<string, TextureSlot>();
        private readonly Shader defaults;
        private readonly string suffix;

        public Material Material { get; }

        /// <summary>The shader the author chose: the original one for a locked material.</summary>
        public string ShaderName { get; }

        public bool Locked { get; }

        public MaterialProps( Material material )
        {
            Material = material;
            var shader = material.shader;
            ShaderName = shader != null ? shader.name : "";
            defaults = shader;

            var original = material.GetTag( "OriginalShader", false, "" );
            if ( !string.IsNullOrEmpty( original ) && ShaderName.StartsWith( "Hidden/", StringComparison.Ordinal ) )
            {
                Locked = true;
                ShaderName = original;
                var found = Shader.Find( original );
                if ( found == null )
                {
                    var guid = material.GetTag( "OriginalShaderGUID", false, "" );
                    var path = string.IsNullOrEmpty( guid ) ? null : AssetDatabase.GUIDToAssetPath( guid );
                    if ( !string.IsNullOrEmpty( path ) ) found = AssetDatabase.LoadAssetAtPath<Shader>( path );
                }

                if ( found != null ) defaults = found;
                suffix = CleanSuffix( material.GetTag( "thry_rename_suffix", false, material.name ) );
            }

            Read( material );
        }

        private void Read( Material material )
        {
            var saved = new SerializedObject( material ).FindProperty( "m_SavedProperties" );
            if ( saved == null ) return;

            var texEnvs = saved.FindPropertyRelative( "m_TexEnvs" );
            for ( var i = 0; texEnvs != null && i < texEnvs.arraySize; i++ )
            {
                var entry = texEnvs.GetArrayElementAtIndex( i );
                var value = entry.FindPropertyRelative( "second" );
                textures[entry.FindPropertyRelative( "first" ).stringValue] = new TextureSlot
                {
                    Texture = value.FindPropertyRelative( "m_Texture" ).objectReferenceValue as Texture,
                    Scale = value.FindPropertyRelative( "m_Scale" ).vector2Value,
                    Offset = value.FindPropertyRelative( "m_Offset" ).vector2Value,
                };
            }

            foreach ( var list in new[] { "m_Ints", "m_Floats" } )
            {
                var values = saved.FindPropertyRelative( list );
                for ( var i = 0; values != null && i < values.arraySize; i++ )
                {
                    var entry = values.GetArrayElementAtIndex( i );
                    var value = entry.FindPropertyRelative( "second" );
                    floats[entry.FindPropertyRelative( "first" ).stringValue] =
                        value.propertyType == SerializedPropertyType.Integer ? value.intValue : value.floatValue;
                }
            }

            var savedColors = saved.FindPropertyRelative( "m_Colors" );
            for ( var i = 0; savedColors != null && i < savedColors.arraySize; i++ )
            {
                var entry = savedColors.GetArrayElementAtIndex( i );
                colors[entry.FindPropertyRelative( "first" ).stringValue] = entry.FindPropertyRelative( "second" ).colorValue;
            }
        }

        // Thry's ShaderOptimizer.CleanStringForPropertyNames: what a locked material's renamed properties end with
        private static string CleanSuffix( string text )
        {
            text = ( text ?? "" ).Trim().Replace( " ", "" );
            var cleaned = new System.Text.StringBuilder();
            foreach ( var b in System.Text.Encoding.UTF8.GetBytes( text ) )
            {
                var word = b >= 65 && b <= 122 && b != 91 && b != 92 && b != 93 && b != 94 && b != 96;
                var digit = b >= 48 && b <= 57;
                if ( word || digit ) cleaned.Append( (char)b );
                else cleaned.Append( b.ToString( "X2" ) );
            }

            return cleaned.ToString();
        }

        /// <summary>The name the value is saved under: the renamed copy when the locked shader animates the property.</summary>
        private string Key<T>( Dictionary<string, T> values, string name )
        {
            if ( Locked && !string.IsNullOrEmpty( suffix ) )
            {
                var renamed = name + "_" + suffix;
                if ( values.ContainsKey( renamed ) && Material.GetTag( name + "Animated", false, "" ) == "2" ) return renamed;
            }

            return name;
        }

        private int DefaultIndex( string name ) => defaults != null ? defaults.FindPropertyIndex( name ) : -1;

        /// <summary>Whether the shader the author chose has the property at all.</summary>
        public bool Has( string name ) => DefaultIndex( name ) >= 0 || floats.ContainsKey( name ) || colors.ContainsKey( name ) || textures.ContainsKey( name );

        /// <summary>Whether the shader the author chose declares the property: tells Poiyomi's versions apart.</summary>
        public bool Declares( string name ) => DefaultIndex( name ) >= 0;

        public float Float( string name, float fallback = 0f )
        {
            if ( floats.TryGetValue( Key( floats, name ), out var value ) ) return value;
            var index = DefaultIndex( name );
            if ( index < 0 ) return fallback;
            switch ( defaults.GetPropertyType( index ) )
            {
                case UnityEngine.Rendering.ShaderPropertyType.Float:
                case UnityEngine.Rendering.ShaderPropertyType.Range:
                    return defaults.GetPropertyDefaultFloatValue( index );
                case UnityEngine.Rendering.ShaderPropertyType.Int:
                    return defaults.GetPropertyDefaultIntValue( index );
                default:
                    return fallback;
            }
        }

        public bool Toggle( string name, bool fallback = false ) => Float( name, fallback ? 1f : 0f ) > 0.5f;

        public int Int( string name, int fallback = 0 ) => Mathf.RoundToInt( Float( name, fallback ) );

        public Color Color( string name, Color fallback )
        {
            if ( colors.TryGetValue( Key( colors, name ), out var value ) ) return value;
            var index = DefaultIndex( name );
            if ( index < 0 ) return fallback;
            var type = defaults.GetPropertyType( index );
            if ( type != UnityEngine.Rendering.ShaderPropertyType.Color && type != UnityEngine.Rendering.ShaderPropertyType.Vector ) return fallback;
            var vector = defaults.GetPropertyDefaultVectorValue( index );
            return new Color( vector.x, vector.y, vector.z, vector.w );
        }

        public Vector4 Vector( string name, Vector4 fallback )
        {
            var color = Color( name, new Color( fallback.x, fallback.y, fallback.z, fallback.w ) );
            return new Vector4( color.r, color.g, color.b, color.a );
        }

        public Texture Texture( string name )
        {
            return textures.TryGetValue( Key( textures, name ), out var slot ) ? slot.Texture : null;
        }

        public Vector2 Scale( string name )
        {
            return textures.TryGetValue( Key( textures, name ), out var slot ) ? slot.Scale : Vector2.one;
        }

        public Vector2 Offset( string name )
        {
            return textures.TryGetValue( Key( textures, name ), out var slot ) ? slot.Offset : Vector2.zero;
        }
    }
}
