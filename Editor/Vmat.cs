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
            if ( on ) Set( name, "1" );
        }

        public void Float( string key, float value ) => Set( key, "\"" + F( value ) + "\"" );

        public void Int( string key, int value ) => Set( key, "\"" + value.ToString( CultureInfo.InvariantCulture ) + "\"" );

        public void Bool( string key, bool value ) => Set( key, value ? "\"1\"" : "\"0\"" );

        /// <summary>A colour's red, green and blue as Unity stores them: sRGB values for a colour, linear ones for an HDR colour.</summary>
        public void Color( string key, Color color ) => Set( key, "\"[" + F( color.r ) + " " + F( color.g ) + " " + F( color.b ) + " 0]\"" );

        public void Vector2( string key, Vector2 value ) => Set( key, "\"[" + F( value.x ) + " " + F( value.y ) + " 0 0]\"" );

        /// <summary>An image by its path from the project's Assets, or a plain colour when there is none.</summary>
        public void Texture( string key, string path, Color fallback )
        {
            if ( !string.IsNullOrEmpty( path ) ) Set( key, "\"" + path + "\"" );
            else Set( key, "\"[" + F( fallback.r ) + " " + F( fallback.g ) + " " + F( fallback.b ) + " " + F( fallback.a ) + "]\"" );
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
