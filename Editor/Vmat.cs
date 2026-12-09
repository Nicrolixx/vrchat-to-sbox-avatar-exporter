using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace VRChatToSbox
{
    /// <summary>
    /// A material for the VRC Toon shader of the s&amp;box project, as the text of a .vmat file.
    ///
    /// The keys are the ones the engine derives from the shader's fields: F_ for a feature, g_fl, g_v, g_n and g_b for a
    /// float, a vector, an integer and a boolean, Texture plus the input's name for an image.
    /// </summary>
    internal sealed class Vmat
    {
        public const string ToonShader = "shaders/avatar/vrc_toon.shader";

        private readonly List<KeyValuePair<string, string>> entries = new List<KeyValuePair<string, string>>();
        private readonly HashSet<string> keys = new HashSet<string>();
        private readonly Dictionary<string, Entry> typed = new Dictionary<string, Entry>();

        internal enum EntryKind
        {
            Feature,
            Float,
            Int,
            Bool,
            Vector,
            Texture,
        }

        /// <summary>One line of the material as values, for a writer that is not the .vmat text.</summary>
        internal sealed class Entry
        {
            public string Key;
            public EntryKind Kind;

            /// <summary>The value: x for a number, all four for a vector, the fallback colour for a texture.</summary>
            public Vector4 Value;

            /// <summary>A texture's path or reference, null when the fallback colour stands for it.</summary>
            public string Texture;
        }

        /// <summary>The material's lines as values, in the order they were set.</summary>
        internal IEnumerable<Entry> Entries
        {
            get
            {
                foreach ( var entry in entries ) yield return typed[entry.Key];
            }
        }

        private void Set( string key, string value, EntryKind kind, Vector4 number, string texture = null )
        {
            Set( key, value );
            typed[key] = new Entry { Key = key, Kind = kind, Value = number, Texture = texture };
        }

        public string Shader { get; set; } = ToonShader;

        private void Set( string key, string value )
        {
            if ( !keys.Add( key ) )
            {
                for ( var i = 0; i < entries.Count; i++ )
                {
                    if ( entries[i].Key == key ) entries[i] = new KeyValuePair<string, string>( key, value );
                }

                return;
            }

            entries.Add( new KeyValuePair<string, string>( key, value ) );
        }

        private static string F( float value ) => value.ToString( "0.######", CultureInfo.InvariantCulture );

        public void Feature( string name, bool on = true )
        {
            if ( on ) Set( name, "1", EntryKind.Feature, new Vector4( 1f, 0f, 0f, 0f ) );
        }

        public void Float( string key, float value ) => Set( key, "\"" + F( value ) + "\"", EntryKind.Float, new Vector4( value, 0f, 0f, 0f ) );

        public void Int( string key, int value ) => Set( key, "\"" + value.ToString( CultureInfo.InvariantCulture ) + "\"", EntryKind.Int, new Vector4( value, 0f, 0f, 0f ) );

        public void Bool( string key, bool value ) => Set( key, value ? "\"1\"" : "\"0\"", EntryKind.Bool, new Vector4( value ? 1f : 0f, 0f, 0f, 0f ) );

        /// <summary>A colour's red, green and blue as Unity stores them: sRGB values for a colour, linear ones for an HDR colour.</summary>
        public void Color( string key, Color color ) => Set( key, "\"[" + F( color.r ) + " " + F( color.g ) + " " + F( color.b ) + " 0]\"", EntryKind.Vector, new Vector4( color.r, color.g, color.b, 0f ) );

        public void Vector2( string key, Vector2 value ) => Set( key, "\"[" + F( value.x ) + " " + F( value.y ) + " 0 0]\"", EntryKind.Vector, new Vector4( value.x, value.y, 0f, 0f ) );

        /// <summary>
        /// Gives the path of an image of one colour (<see cref="TextureExporter.Plain"/>), or null to leave the colour to
        /// the reader.
        /// </summary>
        public Func<Color, string> Plain { get; set; }

        /// <summary>An image by its path from the project's Assets, or a plain colour when there is none.</summary>
        public void Texture( string key, string path, Color fallback )
        {
            var colour = new Vector4( fallback.r, fallback.g, fallback.b, fallback.a );
            if ( !string.IsNullOrEmpty( path ) )
            {
                Set( key, "\"" + path + "\"", EntryKind.Texture, colour, path );
                return;
            }

            // A .vmat gets an image of the colour; a bundle keeps the colour, and its entry has no texture
            var plain = Plain?.Invoke( fallback );
            if ( !string.IsNullOrEmpty( plain ) ) Set( key, "\"" + plain + "\"", EntryKind.Texture, colour );
            else Set( key, "\"[" + F( fallback.r ) + " " + F( fallback.g ) + " " + F( fallback.b ) + " " + F( fallback.a ) + "]\"", EntryKind.Texture, colour );
        }

        public string Build()
        {
            var text = new StringBuilder();
            text.Append( "// THIS FILE IS AUTO-GENERATED\n\n" );
            text.Append( "Layer0\n{\n" );
            text.Append( "\tshader \"" ).Append( Shader ).Append( "\"\n\n" );
            foreach ( var entry in entries ) text.Append( '\t' ).Append( entry.Key ).Append( ' ' ).Append( entry.Value ).Append( '\n' );
            text.Append( "}\n" );
            return text.ToString();
        }
    }
}
