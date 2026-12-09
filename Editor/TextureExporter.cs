using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace VRChatToSbox
{
    internal enum TextureKind
    {
        /// <summary>Colour with its alpha channel.</summary>
        Color,

        /// <summary>Data read as it is stored: masks, metallic and smoothness.</summary>
        Linear,

        /// <summary>A tangent space normal map, written as plain RGB whatever Unity packed it into.</summary>
        Normal,
    }

    /// <summary>What to change in a texture's pixels on the way out.</summary>
    internal struct TextureEdit
    {
        /// <summary>0 to 3 writes that channel as a grey image, -1 keeps the colours.</summary>
        public int Channel;

        public bool Invert;

        /// <summary>A second texture blended into the alpha channel, as Poiyomi's alpha map does.</summary>
        public Texture AlphaMask;

        /// <summary>1 replace, 2 multiply, 3 add, 4 subtract.</summary>
        public int AlphaMaskMode;

        public bool AlphaMaskInvert;
        public float AlphaMaskStrength;
        public float AlphaMaskOffset;

        public static TextureEdit None => new TextureEdit { Channel = -1, AlphaMaskStrength = 1f };

        public static TextureEdit Mask( int channel, bool invert ) => new TextureEdit { Channel = channel, Invert = invert, AlphaMaskStrength = 1f };

        public bool IsNone => Channel < 0 && !Invert && AlphaMask == null;

        public string Key => string.Format( CultureInfo.InvariantCulture, "{0}|{1}|{2}|{3}|{4}|{5}|{6}", Channel, Invert,
            AlphaMask != null ? AlphaMask.GetInstanceID() : 0, AlphaMaskMode, AlphaMaskInvert, AlphaMaskStrength, AlphaMaskOffset );
    }

    /// <summary>A texture of an avatar bundle: block compressed, with its smaller copies, the top row first.</summary>
    internal sealed class BundledTexture
    {
        public const byte FormatRgba8888 = 1;
        public const byte FormatBc7 = 2;

        public int Width;
        public int Height;
        public byte Format;
        public int MipCount;
        public bool Srgb;
        public byte[] Data;
    }

    /// <summary>
    /// Writes the textures a material uses into the s&amp;box project, once each, and returns the paths a .vmat refers to.
    /// For an avatar bundle the textures are kept in memory instead, and a material refers to them by their number.
    /// </summary>
    internal sealed class TextureExporter
    {
        /// <summary>What a bundled texture's reference starts with, followed by its number.</summary>
        public const string BundleReference = "@";

        /// <summary>The textures of the bundle, when the exporter was made for one.</summary>
        public readonly List<BundledTexture> Bundled;

        private static readonly HashSet<string> CopyableExtensions = new HashSet<string>( StringComparer.OrdinalIgnoreCase ) { ".png", ".jpg", ".jpeg", ".tga" };

        private readonly string folder;
        private readonly string relativeFolder;
        private readonly int maxSize;
        private readonly ExportReport report;
        private readonly Dictionary<string, string> written = new Dictionary<string, string>();
        private readonly NameTable names = new NameTable();

        public int Count => written.Count;

        /// <summary>An exporter that keeps the textures for an avatar bundle and writes no file.</summary>
        public TextureExporter( int maxSize, ExportReport report )
        {
            this.maxSize = Mathf.Max( 16, maxSize );
            this.report = report;
            Bundled = new List<BundledTexture>();
        }

        /// <param name="folder">Absolute folder the images go to.</param>
        /// <param name="relativeFolder">The same folder from the s&amp;box project's Assets, with forward slashes.</param>
        public TextureExporter( string folder, string relativeFolder, int maxSize, ExportReport report )
        {
            this.folder = folder;
            this.relativeFolder = relativeFolder.TrimEnd( '/' );
            this.maxSize = Mathf.Max( 16, maxSize );
            this.report = report;
        }

        /// <summary>The texture's path for a .vmat, or null when it cannot be exported.</summary>
        public string Export( Texture texture, TextureKind kind ) => Export( texture, kind, TextureEdit.None );

        public string Export( Texture texture, TextureKind kind, TextureEdit edit )
        {
            // An alpha mask with no main texture still shapes the material: it is baked over plain white
            var maskOnly = texture == null && edit.AlphaMask != null && edit.AlphaMaskMode > 0;
            if ( maskOnly ) texture = edit.AlphaMask;

            if ( texture == null ) return null;
            if ( !( texture is Texture2D ) && !( texture is RenderTexture ) )
            {
                report.Warn( $"Texture '{texture.name}' is a {texture.GetType().Name}: not exported." );
                return null;
            }

            var key = texture.GetInstanceID() + "|" + kind + "|" + edit.Key + ( maskOnly ? "|mask" : "" );
            if ( written.TryGetValue( key, out var known ) ) return known;

            string result = null;
            try
            {
                result = Write( texture, kind, edit, maskOnly );
            }
            catch ( Exception e )
            {
                report.Warn( $"Texture '{texture.name}' could not be exported: {e.Message}" );
            }

            written[key] = result;
            return result;
        }

        /// <summary>
        /// A small image of one colour, for a material's texture the avatar has none for. The engine reads a colour
        /// written in a .vmat in place of a texture ("[1 1 1 1]") as bytes, which makes white nearly black and nearly
        /// transparent: an image says what it means. Null for a bundle, which carries the colour itself.
        /// </summary>
        public string Plain( Color colour )
        {
            if ( Bundled != null ) return null;

            var pixel = (Color32)colour;
            var name = string.Format( CultureInfo.InvariantCulture, "plain_{0:x2}{1:x2}{2:x2}{3:x2}", pixel.r, pixel.g, pixel.b, pixel.a );
            if ( written.TryGetValue( name, out var known ) ) return known;

            Directory.CreateDirectory( folder );
            var output = new Texture2D( 4, 4, TextureFormat.RGBA32, false, true );
            try
            {
                var pixels = new Color32[16];
                for ( var i = 0; i < pixels.Length; i++ ) pixels[i] = pixel;
                output.SetPixels32( pixels );
                output.Apply( false, false );

                var fileName = names.Unique( name, "texture" ).ToLowerInvariant() + ".png";
                File.WriteAllBytes( Path.Combine( folder, fileName ), output.EncodeToPNG() );
                written[name] = relativeFolder + "/" + fileName;
                return written[name];
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate( output );
            }
        }

        private string Write( Texture texture, TextureKind kind, TextureEdit edit, bool maskOnly )
        {
            if ( Bundled == null ) Directory.CreateDirectory( folder );

            var assetPath = AssetDatabase.GetAssetPath( texture );
            var importer = string.IsNullOrEmpty( assetPath ) ? null : AssetImporter.GetAtPath( assetPath ) as TextureImporter;
            var suffix = edit.IsNone ? "" : edit.Channel >= 0 ? "_" + "rgba"[edit.Channel] + ( edit.Invert ? "i" : "" ) : "_a";

            // The source image as the author made it, when nothing has to change in it
            if ( Bundled == null && edit.IsNone && importer != null && CanCopy( assetPath, importer ) )
            {
                var extension = Path.GetExtension( assetPath ).ToLowerInvariant();
                var copyName = names.Unique( texture.name, "texture" ).ToLowerInvariant() + extension;
                File.Copy( assetPath, Path.Combine( folder, copyName ), true );
                return relativeFolder + "/" + copyName;
            }

            var packedNormal = kind == TextureKind.Normal && importer != null && importer.textureType == TextureImporterType.NormalMap;
            var size = FitSize( texture.width, texture.height );
            // Block compression works on squares of four pixels
            if ( Bundled != null ) size = new Vector2Int( Mathf.Max( 4, ( size.x + 3 ) / 4 * 4 ), Mathf.Max( 4, ( size.y + 3 ) / 4 * 4 ) );
            var pixels = Read( texture, size.x, size.y );

            if ( packedNormal ) UnpackNormals( pixels );

            if ( maskOnly )
            {
                for ( var i = 0; i < pixels.Length; i++ ) pixels[i] = new Color32( 255, 255, 255, 255 );
            }

            if ( edit.Channel >= 0 )
            {
                for ( var i = 0; i < pixels.Length; i++ )
                {
                    var p = pixels[i];
                    var value = edit.Channel == 0 ? p.r : edit.Channel == 1 ? p.g : edit.Channel == 2 ? p.b : p.a;
                    if ( edit.Invert ) value = (byte)( 255 - value );
                    pixels[i] = new Color32( value, value, value, 255 );
                }
            }
            else if ( edit.Invert )
            {
                for ( var i = 0; i < pixels.Length; i++ )
                {
                    var p = pixels[i];
                    pixels[i] = new Color32( (byte)( 255 - p.r ), (byte)( 255 - p.g ), (byte)( 255 - p.b ), p.a );
                }
            }

            if ( edit.AlphaMask != null && edit.AlphaMaskMode > 0 )
            {
                var mask = Read( edit.AlphaMask, size.x, size.y );
                for ( var i = 0; i < pixels.Length; i++ )
                {
                    var p = pixels[i];
                    var m = Mathf.Clamp01( mask[i].r / 255f * edit.AlphaMaskStrength + ( edit.AlphaMaskInvert ? -edit.AlphaMaskOffset : edit.AlphaMaskOffset ) );
                    if ( edit.AlphaMaskInvert ) m = 1f - m;
                    var a = p.a / 255f;
                    switch ( edit.AlphaMaskMode )
                    {
                        case 1: a = m; break;
                        case 2: a *= m; break;
                        case 3: a = Mathf.Clamp01( a + m ); break;
                        case 4: a = Mathf.Clamp01( a - m ); break;
                    }

                    pixels[i] = new Color32( p.r, p.g, p.b, (byte)Mathf.RoundToInt( a * 255f ) );
                }
            }

            var opaque = kind != TextureKind.Color || edit.Channel >= 0;
            if ( !opaque )
            {
                opaque = true;
                for ( var i = 0; i < pixels.Length; i++ )
                {
                    if ( pixels[i].a == 255 ) continue;
                    opaque = false;
                    break;
                }
            }

            if ( Bundled != null ) return Bundle( pixels, size, kind );

            var output = new Texture2D( size.x, size.y, opaque ? TextureFormat.RGB24 : TextureFormat.RGBA32, false, true );
            try
            {
                output.SetPixels32( pixels );
                output.Apply( false, false );
                var fileName = names.Unique( texture.name + suffix, "texture" ).ToLowerInvariant() + ".png";
                File.WriteAllBytes( Path.Combine( folder, fileName ), output.EncodeToPNG() );
                return relativeFolder + "/" + fileName;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate( output );
            }
        }

        /// <summary>
        /// Keeps the pixels for the bundle as the graphics card takes them: BC7 blocks, every smaller copy down to four
        /// pixels, and the top row first where Unity has the bottom one.
        /// </summary>
        private string Bundle( Color32[] pixels, Vector2Int size, TextureKind kind )
        {
            var flipped = new Color32[pixels.Length];
            for ( var y = 0; y < size.y; y++ ) Array.Copy( pixels, y * size.x, flipped, ( size.y - 1 - y ) * size.x, size.x );

            var mips = 1;
            for ( var smallest = Mathf.Min( size.x, size.y ); smallest >= 8; smallest /= 2 ) mips++;

            var srgb = kind == TextureKind.Color;
            var output = new Texture2D( size.x, size.y, TextureFormat.RGBA32, mips, !srgb );
            try
            {
                output.SetPixels32( flipped );
                output.Apply( true, false );

                var bundled = new BundledTexture { Width = size.x, Height = size.y, MipCount = mips, Srgb = srgb };
                EditorUtility.CompressTexture( output, TextureFormat.BC7, TextureCompressionQuality.Normal );
                if ( output.format == TextureFormat.BC7 )
                {
                    bundled.Format = BundledTexture.FormatBc7;
                }
                else
                {
                    // No BC7 on this machine: the pixels as they are
                    bundled.Format = BundledTexture.FormatRgba8888;
                }

                bundled.Data = output.GetRawTextureData();
                Bundled.Add( bundled );
                return BundleReference + ( Bundled.Count - 1 ).ToString( CultureInfo.InvariantCulture );
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate( output );
            }
        }

        private bool CanCopy( string assetPath, TextureImporter importer )
        {
            if ( !CopyableExtensions.Contains( Path.GetExtension( assetPath ) ) ) return false;
            if ( !File.Exists( assetPath ) ) return false;
            if ( importer.textureShape != TextureImporterShape.Texture2D ) return false;
            if ( importer.alphaSource == TextureImporterAlphaSource.FromGrayScale ) return false;
            if ( importer.convertToNormalmap || importer.flipGreenChannel ) return false;

            importer.GetSourceTextureWidthAndHeight( out var width, out var height );
            return width > 0 && height > 0 && width <= maxSize && height <= maxSize;
        }

        private Vector2Int FitSize( int width, int height )
        {
            var largest = Mathf.Max( width, height );
            if ( largest <= maxSize ) return new Vector2Int( Mathf.Max( 1, width ), Mathf.Max( 1, height ) );
            var scale = (float)maxSize / largest;
            return new Vector2Int( Mathf.Max( 1, Mathf.RoundToInt( width * scale ) ), Mathf.Max( 1, Mathf.RoundToInt( height * scale ) ) );
        }

        /// <summary>
        /// The texture's stored values, top row last as Unity keeps them: drawn into a target of the same colour space, so
        /// what comes back is what the source image held.
        /// </summary>
        private static Color32[] Read( Texture texture, int width, int height )
        {
            var srgb = GraphicsFormatUtility.IsSRGBFormat( texture.graphicsFormat );
            var target = RenderTexture.GetTemporary( width, height, 0, RenderTextureFormat.ARGB32, srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear );
            var previous = RenderTexture.active;
            var copy = new Texture2D( width, height, TextureFormat.RGBA32, false, !srgb );
            try
            {
                Graphics.Blit( texture, target );
                RenderTexture.active = target;
                copy.ReadPixels( new Rect( 0, 0, width, height ), 0, 0, false );
                copy.Apply( false, false );
                return copy.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary( target );
                UnityEngine.Object.DestroyImmediate( copy );
            }
        }

        // Unity keeps a normal map's x in the alpha channel (DXT5nm) or the red one (BC5), and drops z
        private static void UnpackNormals( Color32[] pixels )
        {
            for ( var i = 0; i < pixels.Length; i++ )
            {
                var p = pixels[i];
                var x = p.r / 255f * ( p.a / 255f ) * 2f - 1f;
                var y = p.g / 255f * 2f - 1f;
                var z = Mathf.Sqrt( Mathf.Max( 0f, 1f - x * x - y * y ) );
                pixels[i] = new Color32( ToByte( x ), ToByte( y ), ToByte( z ), 255 );
            }
        }

        private static byte ToByte( float signed ) => (byte)Mathf.Clamp( Mathf.RoundToInt( ( signed * 0.5f + 0.5f ) * 255f ), 0, 255 );
    }
}
