using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace VRChatToSbox
{
    /// <summary>
    /// Unity's space (left-handed, Y up, Z forward, metres) to the two spaces the export writes in.
    ///
    /// The model file is written the way the engine's own sources are: right-handed, Z up, the character facing -Y.
    /// ModelDoc turns that to face +X when it compiles, which is the space bones and attachments have in game.
    /// Both are in inches.
    /// </summary>
    internal static class Coords
    {
        public const float MetersToUnits = 39.37f;

        /// <summary>A point in the compiled model's space: X forward, Y left, Z up.</summary>
        public static Vector3 Position( Vector3 p ) => new Vector3( p.z, -p.x, p.y ) * MetersToUnits;

        public static Vector3 Direction( Vector3 d ) => new Vector3( d.z, -d.x, d.y );

        public static float Length( float meters ) => meters * MetersToUnits;

        /// <summary>A point in the model file's space: X to the character's left, Y backward, Z up.</summary>
        public static Vector3 FilePosition( Vector3 p ) => new Vector3( -p.x, -p.z, p.y ) * MetersToUnits;

        public static Vector3 FileDirection( Vector3 d ) => new Vector3( -d.x, -d.z, d.y );

        public static Quaternion FileRotation( Quaternion q ) => new Quaternion( q.x, q.z, -q.y, q.w );

        // The quarter turn about Z that ModelDoc gives a model: the file's -Y becomes the model's +X
        private static readonly Quaternion FileToModel = new Quaternion( 0f, 0f, 0.70710678f, 0.70710678f );

        /// <summary>A bone's rotation in the compiled model's space: what the engine gives for a bone of a compiled model.</summary>
        public static Quaternion ModelRotation( Quaternion q ) => FileToModel * FileRotation( q );
    }

    /// <summary>
    /// Names that survive the FBX exporter, ModelDoc and the engine unchanged: letters, digits and underscores.
    /// </summary>
    internal sealed class NameTable
    {
        private readonly HashSet<string> used = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
        private readonly string separator;

        /// <param name="separator">What goes between a name and the number that makes it unique.</param>
        public NameTable( string separator = "_" )
        {
            this.separator = separator;
        }

        public static string Clean( string name, string fallback )
        {
            var text = new StringBuilder();
            foreach ( var c in name ?? "" )
            {
                if ( c < 128 && ( char.IsLetterOrDigit( c ) || c == '_' ) ) text.Append( c );
                else if ( text.Length > 0 && text[text.Length - 1] != '_' ) text.Append( '_' );
            }

            var result = text.ToString().Trim( '_' );
            if ( result.Length == 0 ) result = fallback;
            if ( char.IsDigit( result[0] ) ) result = "n" + result;
            return result;
        }

        /// <summary>A cleaned name no earlier call returned, whatever the case.</summary>
        public string Unique( string name, string fallback )
        {
            var cleaned = Clean( name, fallback );
            var candidate = cleaned;
            for ( var i = 2; !used.Add( candidate ); i++ ) candidate = cleaned + separator + i.ToString( CultureInfo.InvariantCulture );
            return candidate;
        }

        public void Reserve( string name ) => used.Add( name );
    }

    /// <summary>
    /// Reads the VRChat SDK's and build tools' types without referencing their assemblies, so the exporter compiles in any
    /// project.
    /// </summary>
    internal static class Reflect
    {
        public static Type FindType( string fullName )
        {
            foreach ( var assembly in AppDomain.CurrentDomain.GetAssemblies() )
            {
                Type type = null;
                try { type = assembly.GetType( fullName, false ); }
                catch ( Exception ) { }
                if ( type != null ) return type;
            }

            return null;
        }

        public static object Get( object target, string member )
        {
            if ( target == null ) return null;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            for ( var type = target.GetType(); type != null; type = type.BaseType )
            {
                var field = type.GetField( member, flags | BindingFlags.DeclaredOnly );
                if ( field != null ) return field.GetValue( target );
                var property = type.GetProperty( member, flags | BindingFlags.DeclaredOnly );
                if ( property != null && property.CanRead ) return property.GetValue( target );
            }

            return null;
        }

        public static T Get<T>( object target, string member, T fallback = default )
        {
            var value = Get( target, member );
            if ( value is T typed ) return typed;
            if ( value == null ) return fallback;
            try { return (T)Convert.ChangeType( value, typeof( T ), CultureInfo.InvariantCulture ); }
            catch ( Exception ) { return fallback; }
        }

        /// <summary>An enum field's value as its name ("Angle"), or the fallback.</summary>
        public static string EnumName( object target, string member, string fallback )
        {
            var value = Get( target, member );
            return value != null && value.GetType().IsEnum ? value.ToString() : fallback;
        }

        public static IEnumerable<T> List<T>( object target, string member ) where T : class
        {
            if ( Get( target, member ) is System.Collections.IEnumerable items )
            {
                foreach ( var item in items )
                {
                    if ( item is T typed && !( typed is UnityEngine.Object o && o == null ) ) yield return typed;
                }
            }
        }
    }

    internal static class TransformExtensions
    {
        public static bool IsUnder( this Transform transform, Transform ancestor )
        {
            for ( var t = transform; t != null; t = t.parent )
            {
                if ( t == ancestor ) return true;
            }

            return false;
        }

        public static string PathFrom( this Transform transform, Transform root )
        {
            var parts = new List<string>();
            for ( var t = transform; t != null && t != root; t = t.parent ) parts.Add( t.name );
            parts.Reverse();
            return string.Join( "/", parts );
        }

        public static IEnumerable<Transform> SelfAndDescendants( this Transform transform )
        {
            yield return transform;
            foreach ( Transform child in transform )
            {
                foreach ( var t in child.SelfAndDescendants() ) yield return t;
            }
        }
    }

    internal static class Num
    {
        public static string F( float value ) => value.ToString( "0.######", CultureInfo.InvariantCulture );

        public static float[] Array( Vector3 v ) => new[] { Round( v.x ), Round( v.y ), Round( v.z ) };

        public static float Round( float value ) => (float)Math.Round( value, 5 );

        public static float[] Sample( AnimationCurve curve, int count )
        {
            if ( curve == null || curve.length == 0 ) return null;
            var first = curve.Evaluate( 0f );
            var flat = true;
            var samples = new float[count];
            for ( var i = 0; i < count; i++ )
            {
                samples[i] = Round( curve.Evaluate( count == 1 ? 0f : (float)i / ( count - 1 ) ) );
                if ( Mathf.Abs( samples[i] - first ) > 0.0001f ) flat = false;
            }

            return flat && Mathf.Abs( first - 1f ) < 0.0001f ? null : samples;
        }
    }
}
