using System;
using System.Collections.Generic;
using UnityEngine;

namespace VRChatToSbox
{
    /// <summary>
    /// Turns a Unity material into a VRC Toon material. Poiyomi Toon is converted feature by feature (its 10.0 property
    /// set, with the 9.x differences handled); lilToon and the other shaders keep their colour, opacity, normal map,
    /// emission and what shading they share with the toon shader.
    /// </summary>
    internal static class MaterialConverter
    {
        private static readonly Color White = new Color( 1f, 1f, 1f, 1f );
        private static readonly Color FlatNormal = new Color( 0.5f, 0.5f, 1f, 1f );

        // Poiyomi features the toon shader has no counterpart for, by the toggle that turns them on
        private static readonly KeyValuePair<string, string>[] UnsupportedPoiyomi =
        {
            new KeyValuePair<string, string>( "_EnableOutlines", "outlines" ),
            new KeyValuePair<string, string>( "_DecalEnabled", "decal 0" ),
            new KeyValuePair<string, string>( "_DecalEnabled1", "decal 1" ),
            new KeyValuePair<string, string>( "_DecalEnabled2", "decal 2" ),
            new KeyValuePair<string, string>( "_DecalEnabled3", "decal 3" ),
            new KeyValuePair<string, string>( "_GlitterEnable", "glitter" ),
            new KeyValuePair<string, string>( "_EnableDissolve", "dissolve" ),
            new KeyValuePair<string, string>( "_EnableFlipbook", "flipbook" ),
            new KeyValuePair<string, string>( "_EnableEmission1", "emission 1" ),
            new KeyValuePair<string, string>( "_EnableEmission2", "emission 2" ),
            new KeyValuePair<string, string>( "_EnableEmission3", "emission 3" ),
            new KeyValuePair<string, string>( "_Matcap3Enable", "matcap 2" ),
            new KeyValuePair<string, string>( "_Matcap4Enable", "matcap 3" ),
            new KeyValuePair<string, string>( "_EnableRim2Lighting", "rim lighting 1" ),
            new KeyValuePair<string, string>( "_SubsurfaceScattering", "subsurface scattering" ),
            new KeyValuePair<string, string>( "_ClearCoatBRDF", "clear coat" ),
            new KeyValuePair<string, string>( "_EnableEnvironmentalRim", "environmental rim" ),
            new KeyValuePair<string, string>( "_StylizedSpecular", "stylized reflections" ),
            new KeyValuePair<string, string>( "_EnablePathing", "pathing" ),
            new KeyValuePair<string, string>( "_EnableMirrorOptions", "mirror options" ),
            new KeyValuePair<string, string>( "_EnableTouchGlow", "depth rim lighting" ),
            new KeyValuePair<string, string>( "_BacklightEnabled", "backlight" ),
            new KeyValuePair<string, string>( "_BackFaceEnabled", "back face colour" ),
            new KeyValuePair<string, string>( "_RGBMaskEnabled", "RGBA colour masking" ),
            new KeyValuePair<string, string>( "_DetailEnabled", "detail textures" ),
            new KeyValuePair<string, string>( "_VertexManipulationsEnabled", "vertex options" ),
            new KeyValuePair<string, string>( "_PoiParallax", "parallax" ),
        };

        public static bool IsPoiyomi( MaterialProps props )
        {
            return props.ShaderName.IndexOf( "poiyomi", StringComparison.OrdinalIgnoreCase ) >= 0;
        }

        public static bool IsLilToon( MaterialProps props )
        {
            return props.ShaderName.IndexOf( "liltoon", StringComparison.OrdinalIgnoreCase ) >= 0
                || props.ShaderName.StartsWith( "Hidden/lil", StringComparison.OrdinalIgnoreCase )
                || props.ShaderName.StartsWith( "_lil/", StringComparison.OrdinalIgnoreCase );
        }

        /// <param name="morphs">Whether a mesh that uses the material has blend shapes.</param>
        public static Vmat Convert( Material material, TextureExporter textures, bool morphs, ExportReport report )
        {
            var props = new MaterialProps( material );
            var vmat = new Vmat { Plain = textures.Plain };
            vmat.Feature( "F_MORPH_SUPPORTED", morphs );

            if ( IsPoiyomi( props ) ) Poiyomi( props, textures, vmat, report );
            else if ( IsLilToon( props ) ) LilToon( props, textures, vmat, report );
            else Generic( props, textures, vmat, report );

            return vmat;
        }

        // Unity counts a texture's rows from the bottom, s&box from the top
        private static void TexCoords( MaterialProps props, string texture, Vmat vmat )
        {
            var scale = props.Scale( texture );
            var offset = props.Offset( texture );
            if ( scale == Vector2.one && offset == Vector2.zero ) return;
            vmat.Vector2( "g_vTexCoordScale", scale );
            vmat.Vector2( "g_vTexCoordOffset", new Vector2( offset.x, 1f - scale.y - offset.y ) );
        }

        private static string Mask( MaterialProps props, TextureExporter textures, string texture, string channel, string invert )
        {
            var source = props.Texture( texture );
            if ( source == null ) return null;
            return textures.Export( source, TextureKind.Linear, TextureEdit.Mask( Mathf.Clamp( props.Int( channel, 0 ), 0, 3 ), props.Toggle( invert ) ) );
        }

        private static void Poiyomi( MaterialProps p, TextureExporter textures, Vmat vmat, ExportReport report )
        {
            var name = p.Material.name;

            // Rendering preset: 0 opaque, 1 cutout, 9 cutout with blending, 2 to 7 the blended modes
            var mode = p.Int( "_Mode", 0 );
            var cutout = mode == 1 || mode == 9;
            var transparent = mode >= 2 && mode <= 7;
            vmat.Feature( "F_CUTOUT", cutout );
            vmat.Feature( "F_TRANSPARENT", transparent );
            if ( cutout ) vmat.Float( "g_flAlphaCutoff", Mathf.Clamp( p.Float( "_Cutoff", 0.5f ), 0.01f, 0.99f ) );
            if ( mode >= 4 && mode <= 7 ) report.Info( $"Material '{name}': additive or multiplicative blending becomes alpha blending." );
            vmat.Feature( "F_RENDER_BACKFACES", p.Int( "_Cull", 2 ) == 0 );

            // Colour and opacity
            var edit = TextureEdit.None;
            var alphaMask = p.Texture( "_AlphaMask" );
            if ( alphaMask != null && ( cutout || transparent ) && p.Int( "_MainAlphaMaskMode", 2 ) != 0 )
            {
                edit.AlphaMask = alphaMask;
                edit.AlphaMaskMode = p.Int( "_MainAlphaMaskMode", 2 );
                edit.AlphaMaskInvert = p.Toggle( "_AlphaMaskInvert" );
                edit.AlphaMaskStrength = p.Float( "_AlphaMaskBlendStrength", 1f );
                edit.AlphaMaskOffset = p.Float( "_AlphaMaskValue", 0f );
            }

            var color = p.Color( "_Color", White );
            vmat.Texture( "TextureColor", textures.Export( p.Texture( "_MainTex" ), TextureKind.Color, edit ), White );
            vmat.Color( "g_vTint", color );
            if ( cutout || transparent ) vmat.Float( "g_flOpacityScale", Mathf.Clamp01( color.a + p.Float( "_AlphaMod", 0f ) ) );
            TexCoords( p, p.Texture( "_MainTex" ) == null && edit.AlphaMask != null ? "_AlphaMask" : "_MainTex", vmat );

            if ( p.Toggle( "_MainColorAdjustToggle" ) )
            {
                vmat.Feature( "F_COLOR_ADJUST" );
                vmat.Float( "g_flSaturation", p.Float( "_Saturation", 0f ) );
                vmat.Float( "g_flBrightness", p.Float( "_MainBrightness", 0f ) );
                vmat.Float( "g_flGamma", p.Float( "_MainGamma", 1f ) );
                if ( p.Toggle( "_MainHueShiftToggle" ) )
                {
                    vmat.Float( "g_flHueShift", Mathf.Repeat( p.Float( "_MainHueShift", 0f ), 1f ) );
                    vmat.Bool( "g_bHueShiftHsv", p.Int( "_MainHueShiftColorSpace", 0 ) == 1 );
                }
            }

            var bump = p.Texture( "_BumpMap" );
            if ( bump != null )
            {
                vmat.Feature( "F_NORMAL_MAP" );
                vmat.Texture( "TextureBump", textures.Export( bump, TextureKind.Normal ), FlatNormal );
                vmat.Float( "g_flBumpScale", p.Float( "_BumpScale", 1f ) );
            }

            PoiyomiShading( p, textures, vmat, report );

            if ( p.Toggle( "_EnableEmission" ) )
            {
                vmat.Feature( "F_EMISSION" );
                vmat.Texture( "TextureEmissionMap", textures.Export( p.Texture( "_EmissionMap" ), TextureKind.Color ), White );
                vmat.Texture( "TextureEmissionMask", Mask( p, textures, "_EmissionMask", "_EmissionMaskChannel", "_EmissionMaskInvert" ), White );
                vmat.Color( "g_vEmissionColor", p.Color( "_EmissionColor", White ) );
                vmat.Float( "g_flEmissionStrength", p.Float( "_EmissionStrength", 0f ) );
                vmat.Float( "g_flEmissionBaseColorMix", p.Toggle( "_EmissionBaseColorAsMap" ) ? 1f : 0f );
            }

            if ( p.Toggle( "_EnableRimLighting" ) )
            {
                if ( p.Int( "_RimStyle", 0 ) == 0 ) PoiyomiRim( p, textures, vmat );
                else report.Warn( $"Material '{name}': only Poiyomi's own rim lighting style is converted, the rim is left out." );
            }

            if ( p.Toggle( "_MatcapEnable" ) ) PoiyomiMatcap( p, textures, vmat, "F_MATCAP", "_Matcap", "Matcap", true );
            if ( p.Toggle( "_Matcap2Enable" ) ) PoiyomiMatcap( p, textures, vmat, "F_MATCAP2", "_Matcap2", "Matcap2", false );

            if ( p.Toggle( "_MochieBRDF" ) )
            {
                vmat.Feature( "F_SPECULAR" );
                vmat.Texture( "TextureMetallicSmoothness", textures.Export( p.Texture( "_MochieMetallicMaps" ), TextureKind.Linear ), White );
                vmat.Float( "g_flMetallic", p.Float( "_MochieMetallicMultiplier", 0f ) );
                vmat.Float( "g_flSmoothness", p.Float( "_MochieRoughnessMultiplier", 1f ) );
                vmat.Float( "g_flSpecularStrength", p.Float( "_MochieSpecularStrength", 1f ) );
                vmat.Float( "g_flReflectionStrength", p.Float( "_MochieReflectionStrength", 1f ) );
            }

            var missing = new List<string>();
            foreach ( var feature in UnsupportedPoiyomi )
            {
                if ( p.Toggle( feature.Key ) ) missing.Add( feature.Value );
            }

            if ( missing.Count > 0 ) report.Warn( $"Material '{name}': not converted: {string.Join( ", ", missing )}." );
        }

        private static void PoiyomiShading( MaterialProps p, TextureExporter textures, Vmat vmat, ExportReport report )
        {
            // 0 texture ramp, 1 multilayer math, 2 wrapped, 3 skin, 4 shade map, 5 flat, 6 realistic, 7 cloth, 8 SDF
            var lighting = p.Toggle( "_ShadingEnabled", true ) ? p.Int( "_LightingMode", 5 ) : 5;
            var strength = p.Float( "_ShadowStrength", 1f );
            switch ( lighting )
            {
                case 0:
                    vmat.Int( "g_nShadingMode", 1 );
                    vmat.Texture( "TextureRamp", textures.Export( p.Texture( "_ToonRamp" ), TextureKind.Color ), White );
                    vmat.Float( "g_flRampOffset", p.Float( "_ShadowOffset", 0f ) );
                    vmat.Color( "g_vShadowTint", p.Color( "_LightingShadowColor", White ) );
                    vmat.Float( "g_flShadowStrength", strength );
                    break;

                case 1:
                    vmat.Int( "g_nShadingMode", 2 );
                    vmat.Color( "g_vShadowColor", p.Color( "_ShadowColor", new Color( 0.82f, 0.76f, 0.85f ) ) );
                    vmat.Float( "g_flShadowBorder", p.Float( "_ShadowBorder", 0.5f ) );
                    vmat.Float( "g_flShadowBlur", p.Float( "_ShadowBlur", 0.1f ) );
                    vmat.Float( "g_flShadowStrength", strength );
                    break;

                case 4:
                    vmat.Int( "g_nShadingMode", 2 );
                    vmat.Color( "g_vShadowColor", p.Color( "_1st_ShadeColor", new Color( 0.75f, 0.75f, 0.8f ) ) );
                    vmat.Float( "g_flShadowBorder", p.Float( "_BaseColor_Step", 0.5f ) );
                    vmat.Float( "g_flShadowBlur", Mathf.Max( 0.01f, p.Float( "_BaseShade_Feather", 0.1f ) ) );
                    vmat.Float( "g_flShadowStrength", strength );
                    break;

                case 5:
                    vmat.Int( "g_nShadingMode", 0 );
                    break;

                default:
                    // The smooth modes: a soft edge over the whole light map, close to a wrapped diffuse term
                    vmat.Int( "g_nShadingMode", 2 );
                    vmat.Color( "g_vShadowColor", new Color( 0.55f, 0.55f, 0.6f ) );
                    vmat.Float( "g_flShadowBorder", 0.5f );
                    vmat.Float( "g_flShadowBlur", 1f );
                    vmat.Float( "g_flShadowStrength", lighting == 7 ? 1f : strength );
                    report.Info( $"Material '{p.Material.name}': its shading type has no exact counterpart, a soft two-tone shadow is used." );
                    break;
            }

            vmat.Float( "g_flMinBrightness", Mathf.Clamp01( p.Float( "_LightingMinLightBrightness", 0f ) ) );
            vmat.Float( "g_flLightCap", p.Toggle( "_LightingCapEnabled", true ) ? Mathf.Clamp( p.Float( "_LightingCap", 1f ), 0f, 10f ) : 10f );
        }

        private static void PoiyomiRim( MaterialProps p, TextureExporter textures, Vmat vmat )
        {
            var color = p.Color( "_RimLightColor", White );
            vmat.Feature( "F_RIM" );
            vmat.Color( "g_vRimColor", color );
            vmat.Float( "g_flRimAlpha", color.a );
            vmat.Texture( "TextureRimMask", Mask( p, textures, "_RimMask", "_RimMaskChannel", "_RimMaskInvert" ), White );

            var width = p.Float( "_RimWidth", 0.8f );
            vmat.Float( "g_flRimWidth", width );
            if ( p.Declares( "_RimSharpness" ) )
            {
                // Before 10.0 the rim fell off between the sharpness and the width
                var edge = Mathf.Lerp( -0.05f, 1f, width );
                vmat.Float( "g_flRimBlur", Mathf.Clamp01( edge - Mathf.Min( p.Float( "_RimSharpness", 0.25f ), edge ) ) );
            }
            else
            {
                vmat.Float( "g_flRimBlur", p.Float( "_RimBlur", 0.65f ) );
                vmat.Bool( "g_bRimLinear", p.Toggle( "_RimLinear" ) );
            }

            vmat.Float( "g_flRimPower", p.Float( "_RimPower", 1f ) );
            vmat.Int( "g_nRimBlendMode", Mathf.Clamp( p.Int( "_RimPoiBlendMode", 0 ), 0, 4 ) );
            vmat.Float( "g_flRimBlendStrength", p.Float( "_RimBlendStrength", 1f ) );
            vmat.Float( "g_flRimBaseColorMix", p.Float( "_RimBaseColorMix", 0f ) );
            vmat.Float( "g_flRimBrightness", p.Float( "_RimBrightness", 1f ) );
            vmat.Float( "g_flRimEmission", p.Float( "_RimStrength", 0f ) );
            vmat.Float( "g_flRimShadowMask", p.Toggle( "_RimShadowToggle" ) ? p.Float( "_RimShadowMaskStrength", 1f ) : 0f );
            vmat.Bool( "g_bRimInvert", p.Toggle( "_RimLightingInvert" ) );
        }

        /// <param name="source">"_Matcap" or "_Matcap2": the prefix of Poiyomi's properties.</param>
        /// <param name="target">"Matcap" or "Matcap2": the toon shader's group.</param>
        private static void PoiyomiMatcap( MaterialProps p, TextureExporter textures, Vmat vmat, string feature, string source, string target, bool lightMask )
        {
            var color = p.Color( source + "Color", White );
            vmat.Feature( feature );
            vmat.Texture( "Texture" + target + "Map", textures.Export( p.Texture( source ), TextureKind.Color ), White );
            vmat.Texture( "Texture" + target + "Mask", Mask( p, textures, source + "Mask", source + "MaskChannel", source + "MaskInvert" ), White );
            vmat.Color( "g_v" + target + "Color", color );
            vmat.Float( "g_fl" + target + "Alpha", color.a );
            vmat.Float( "g_fl" + target + "Border", p.Float( source + "Border", 0.5f ) );
            vmat.Float( "g_fl" + target + "Intensity", p.Float( source + "Intensity", 1f ) );
            vmat.Float( "g_fl" + target + "Replace", p.Float( source + "Replace", 1f ) );
            vmat.Float( "g_fl" + target + "Multiply", p.Float( source + "Multiply", 0f ) );
            vmat.Float( "g_fl" + target + "Add", p.Float( source + "Add", 0f ) );
            vmat.Float( "g_fl" + target + "Screen", p.Float( source + "Screen", 0f ) );
            vmat.Float( "g_fl" + target + "Mixed", p.Float( source + "Mixed", 0f ) );
            vmat.Float( "g_fl" + target + "Emission", p.Float( source + "EmissionStrength", 0f ) );
            if ( lightMask ) vmat.Float( "g_fl" + target + "LightMask", p.Float( source + "LightMask", 0f ) );
        }

        // Unity's render queues: 2450 and up are alpha tested, 3000 and up are blended
        private static void QueueBlending( MaterialProps p, Vmat vmat, out bool cutout, out bool transparent )
        {
            var queue = p.Material.renderQueue;
            transparent = queue >= 3000;
            cutout = !transparent && queue >= 2450;
            vmat.Feature( "F_CUTOUT", cutout );
            vmat.Feature( "F_TRANSPARENT", transparent );
            if ( cutout ) vmat.Float( "g_flAlphaCutoff", Mathf.Clamp( p.Float( "_Cutoff", 0.5f ), 0.01f, 0.99f ) );
        }

        private static void LilToon( MaterialProps p, TextureExporter textures, Vmat vmat, ExportReport report )
        {
            QueueBlending( p, vmat, out var cutout, out var transparent );
            vmat.Feature( "F_RENDER_BACKFACES", p.Int( "_Cull", 2 ) == 0 );

            var color = p.Color( "_Color", White );
            vmat.Texture( "TextureColor", textures.Export( p.Texture( "_MainTex" ), TextureKind.Color ), White );
            vmat.Color( "g_vTint", color );
            if ( cutout || transparent ) vmat.Float( "g_flOpacityScale", color.a );
            TexCoords( p, "_MainTex", vmat );

            if ( p.Toggle( "_UseBumpMap" ) && p.Texture( "_BumpMap" ) != null )
            {
                vmat.Feature( "F_NORMAL_MAP" );
                vmat.Texture( "TextureBump", textures.Export( p.Texture( "_BumpMap" ), TextureKind.Normal ), FlatNormal );
                vmat.Float( "g_flBumpScale", p.Float( "_BumpScale", 1f ) );
            }

            if ( p.Toggle( "_UseShadow" ) )
            {
                vmat.Int( "g_nShadingMode", 2 );
                vmat.Color( "g_vShadowColor", p.Color( "_ShadowColor", new Color( 0.82f, 0.76f, 0.85f ) ) );
                vmat.Float( "g_flShadowBorder", p.Float( "_ShadowBorder", 0.5f ) );
                vmat.Float( "g_flShadowBlur", p.Float( "_ShadowBlur", 0.1f ) );
                vmat.Float( "g_flShadowStrength", p.Float( "_ShadowStrength", 1f ) );
            }
            else
            {
                vmat.Int( "g_nShadingMode", 0 );
            }

            vmat.Float( "g_flMinBrightness", Mathf.Clamp01( p.Float( "_LightMinLimit", 0.05f ) ) );
            vmat.Float( "g_flLightCap", Mathf.Clamp( p.Float( "_LightMaxLimit", 1f ), 0f, 10f ) );

            if ( p.Toggle( "_UseEmission" ) )
            {
                var emission = p.Color( "_EmissionColor", White );
                vmat.Feature( "F_EMISSION" );
                vmat.Texture( "TextureEmissionMap", textures.Export( p.Texture( "_EmissionMap" ), TextureKind.Color ), White );
                vmat.Texture( "TextureEmissionMask", textures.Export( p.Texture( "_EmissionBlendMask" ), TextureKind.Linear, TextureEdit.Mask( 0, false ) ), White );
                vmat.Color( "g_vEmissionColor", emission );
                vmat.Float( "g_flEmissionStrength", p.Float( "_EmissionBlend", 1f ) );
                vmat.Float( "g_flEmissionBaseColorMix", p.Float( "_EmissionMainStrength", 0f ) );
            }

            if ( p.Toggle( "_UseMatCap" ) )
            {
                var matcap = p.Color( "_MatCapColor", White );
                var blend = p.Float( "_MatCapBlend", 1f );
                var blendMode = p.Int( "_MatCapBlendMode", 1 );   // 0 normal, 1 add, 2 screen, 3 multiply
                vmat.Feature( "F_MATCAP" );
                vmat.Texture( "TextureMatcapMap", textures.Export( p.Texture( "_MatCapTex" ), TextureKind.Color ), White );
                vmat.Texture( "TextureMatcapMask", textures.Export( p.Texture( "_MatCapBlendMask" ), TextureKind.Linear, TextureEdit.Mask( 0, false ) ), White );
                vmat.Color( "g_vMatcapColor", matcap );
                vmat.Float( "g_flMatcapAlpha", matcap.a );
                vmat.Float( "g_flMatcapReplace", blendMode == 0 ? blend : 0f );
                vmat.Float( "g_flMatcapAdd", blendMode == 1 ? blend : 0f );
                vmat.Float( "g_flMatcapScreen", blendMode == 2 ? blend : 0f );
                vmat.Float( "g_flMatcapMultiply", blendMode == 3 ? blend : 0f );
            }

            report.Info( $"Material '{p.Material.name}' (lilToon): colour, shadow, normal map, emission and matcap are converted, the rest is left out." );
        }

        private static void Generic( MaterialProps p, TextureExporter textures, Vmat vmat, ExportReport report )
        {
            QueueBlending( p, vmat, out var cutout, out var transparent );
            vmat.Feature( "F_RENDER_BACKFACES", p.Has( "_Cull" ) && p.Int( "_Cull", 2 ) == 0 );

            var mainTexture = p.Has( "_MainTex" ) ? "_MainTex" : p.Has( "_BaseMap" ) ? "_BaseMap" : "_BaseColorMap";
            var color = p.Color( p.Has( "_Color" ) ? "_Color" : "_BaseColor", White );
            vmat.Texture( "TextureColor", textures.Export( p.Texture( mainTexture ), TextureKind.Color ), White );
            vmat.Color( "g_vTint", color );
            if ( cutout || transparent ) vmat.Float( "g_flOpacityScale", color.a );
            TexCoords( p, mainTexture, vmat );

            var bump = p.Texture( "_BumpMap" );
            if ( bump != null )
            {
                vmat.Feature( "F_NORMAL_MAP" );
                vmat.Texture( "TextureBump", textures.Export( bump, TextureKind.Normal ), FlatNormal );
                vmat.Float( "g_flBumpScale", p.Float( "_BumpScale", 1f ) );
            }

            // A soft shadow over the whole light map, close to the diffuse term of a lit shader
            vmat.Int( "g_nShadingMode", 2 );
            vmat.Color( "g_vShadowColor", new Color( 0.5f, 0.5f, 0.55f ) );
            vmat.Float( "g_flShadowBorder", 0.5f );
            vmat.Float( "g_flShadowBlur", 1f );

            var emission = p.Color( "_EmissionColor", Color.black );
            if ( p.Material.IsKeywordEnabled( "_EMISSION" ) && emission.maxColorComponent > 0.001f )
            {
                vmat.Feature( "F_EMISSION" );
                vmat.Texture( "TextureEmissionMap", textures.Export( p.Texture( "_EmissionMap" ), TextureKind.Color ), White );
                vmat.Texture( "TextureEmissionMask", null, White );
                vmat.Color( "g_vEmissionColor", emission );
                vmat.Float( "g_flEmissionStrength", 1f );
            }

            if ( p.Has( "_Metallic" ) && ( p.Has( "_Glossiness" ) || p.Has( "_Smoothness" ) ) )
            {
                vmat.Feature( "F_SPECULAR" );
                vmat.Texture( "TextureMetallicSmoothness", null, White );
                vmat.Float( "g_flMetallic", Mathf.Clamp01( p.Float( "_Metallic", 0f ) ) );
                vmat.Float( "g_flSmoothness", Mathf.Clamp01( p.Float( p.Has( "_Glossiness" ) ? "_Glossiness" : "_Smoothness", 0.5f ) ) );
            }

            report.Info( $"Material '{p.Material.name}' uses '{p.ShaderName}': only its colour, opacity, normal map and emission are converted." );
        }
    }
}
