# Conversion reference

What the exporter does with each part of a VRChat avatar, down to the property: how the avatar is prepared, how the
model is written, what each Poiyomi, lilToon and standard material property becomes in the VRC Toon material, and
what a PhysBone keeps. The mapping is the one of `Editor/MaterialConverter.cs` and `Editor/AvatarData.cs` in version
0.1.0; the export report tells you, per material, what was left out for your avatar.

## 1. Preparing the avatar

Everything happens on a copy of the avatar, which is deleted at the end.

| Step | What happens | Option |
| --- | --- | --- |
| Copy | The avatar object is instantiated | |
| Optimizers | Components of d4rk Avatar Optimizer, AAO and TexTransTool are removed from the copy: they merge meshes and rewrite shaders, which hides the material properties from the conversion | "Let avatar optimizers run" keeps them |
| Build | `VRCBuildPipelineCallbacks.OnPreprocessAvatar` is called on the copy, by reflection: the call the VRChat SDK makes before an upload. VRCFury, NDMF plugins and every other build hook run. Without VRCFury, NDMF's `AvatarProcessor.ProcessAvatar` is called when NDMF is installed | "Build the avatar like an upload" |
| Default toggles | The FX controller (from the avatar descriptor's playable layers) is assigned to the copy's Animator and played for six seconds, with every parameter at its default: the expression parameters' default values, and VRChat's built-in parameters at the values of a standing, idle, local player (`Upright` 1, `Grounded` 1, `TrackingType` 3, `VRMode` 1, `ScaleFactor` 1, ...). The humanoid bones are then put back where they were | "Apply the avatar's default toggles" |

Why the FX controller is played: a VRCFury avatar's scene shows every outfit and accessory at once, and the look the
avatar loads with only exists once its animator has run. On the test avatar this step brought the export from 1,074
bones and 239 PhysBones down to 499 and 101.

No third-party code is included in the package. VRCFury's licence forbids bundling it, and the build tools are only
reached through the VRChat SDK's public entry point.

## 2. The model

| Unity | s&box |
| --- | --- |
| Skinned and static meshes of enabled renderers | One mesh each, in the pose and with the blend shape weights the copy has after the steps above. Objects tagged `EditorOnly` are left out |
| Bones | The bones that carry weights, the humanoid bones, the bones of PhysBone chains and colliders, and all their parents. Written at unit scale, parents first |
| Bone weights | Up to four per vertex |
| Normals, first UV channel | Kept |
| Vertex colours, second UV channel | Not exported |
| Blend shapes | Morphs: the last frame of each blend shape, stored sparsely (only the vertices it moves) |
| Sub-meshes and material slots | One material per Unity material |
| Metres, Y up, facing +Z | Inches (× 39.37), Z up, facing +X once compiled |

Two choices to know about:

- **DMX, not FBX.** Unity's FBX exporter merges vertices that share a position, which breaks the blend shapes of
  closed lips and eyelids, and it writes every blend shape at full size. The exporter writes Valve's DMX text format
  directly.
- **Morph names are letters and digits only.** In a DMX file an underscore in a morph's name means a combination of
  two morphs, so `vrc.v_aa` becomes `vrcVAa`. The `.vrcav` file holds the names to use.

## 3. Poiyomi Toon

For Poiyomi Toon 10.x, with the 9.x differences handled. Locked materials are read through their `OriginalShader`
tag and their renamed animated properties, so locking does not change the result.

### Rendering

| Poiyomi | VRC Toon |
| --- | --- |
| `_Mode` 0 (opaque) | Opaque |
| `_Mode` 1 (cutout) and 9 (cutout with blending) | `Cutout`, with `AlphaCutoff` from `_Cutoff` |
| `_Mode` 2 to 7 (the blended presets) | `Transparent`. For modes 4 to 7 the report notes that additive or multiplicative blending became alpha blending |
| `_Cull` 0 (off) | Back faces drawn |

### Colour

| Poiyomi | VRC Toon |
| --- | --- |
| `_MainTex` | Colour texture |
| `_Color` | `Tint`; its alpha, plus `_AlphaMod`, becomes `OpacityScale` on cutout and transparent materials |
| `_MainTex` tiling and offset | `TexCoordScale`, `TexCoordOffset` (V is flipped: Unity counts rows from the bottom) |
| `_AlphaMask` with `_MainAlphaMaskMode`, `_AlphaMaskInvert`, `_AlphaMaskBlendStrength`, `_AlphaMaskValue` | Baked into the colour texture's alpha, on cutout and transparent materials. A mask without a main texture is baked over white and its own tiling is used |
| `_MainColorAdjustToggle` | `ColorAdjust`: `_Saturation`, `_MainBrightness`, `_MainGamma` |
| `_MainHueShiftToggle` | `HueShift` from `_MainHueShift`; `_MainHueShiftColorSpace` 1 selects HSV, otherwise OKLab |
| `_BumpMap`, `_BumpScale` | `NormalMap`, `BumpScale` |

### Shading

| Poiyomi `_LightingMode` | VRC Toon |
| --- | --- |
| 0 Texture ramp | `ShadingMode` 1: `_ToonRamp`, `_ShadowOffset` as `RampOffset`, `_LightingShadowColor` as `ShadowTint`, `_ShadowStrength` |
| 1 Multilayer math | `ShadingMode` 2 (two tones), first layer: `_ShadowColor`, `_ShadowBorder`, `_ShadowBlur`, `_ShadowStrength` |
| 4 Shade map | `ShadingMode` 2: `_1st_ShadeColor`, `_BaseColor_Step`, `_BaseShade_Feather` |
| 5 Flat, or shading disabled | `ShadingMode` 0 |
| 2 Wrapped, 3 Skin, 6 Realistic, 7 Cloth, 8 SDF | `ShadingMode` 2 with a soft, wide edge, close to a wrapped diffuse term. The report says so |

| Poiyomi | VRC Toon |
| --- | --- |
| `_LightingMinLightBrightness` | `MinBrightness` |
| `_LightingCapEnabled`, `_LightingCap` | `LightCap` (10 when the cap is off) |

### Emission, rim, matcap, specular

| Poiyomi | VRC Toon |
| --- | --- |
| `_EnableEmission` | `Emission`: `_EmissionMap`, `_EmissionMask` (with its channel and invert), `_EmissionColor`, `_EmissionStrength`, `_EmissionBaseColorAsMap` |
| `_EnableRimLighting` with `_RimStyle` 0 (Poiyomi) | `Rim`: `_RimLightColor` (alpha as `RimAlpha`), `_RimMask`, `_RimWidth`, `_RimBlur` and `_RimLinear` (10.x) or `_RimSharpness` (9.x, turned into a blur), `_RimPower`, `_RimPoiBlendMode`, `_RimBlendStrength`, `_RimBaseColorMix`, `_RimBrightness`, `_RimStrength` as emission, `_RimShadowToggle` with `_RimShadowMaskStrength`, `_RimLightingInvert` |
| `_EnableRimLighting` with another `_RimStyle` | Left out, with a warning |
| `_MatcapEnable`, `_Matcap2Enable` | `Matcap`, `Matcap2`: the matcap texture, its mask (channel and invert), colour (alpha as `MatcapAlpha`), `Border`, `Intensity`, the blend amounts `Replace`, `Multiply`, `Add`, `Screen`, `Mixed`, `EmissionStrength`, and `LightMask` on the first |
| `_MochieBRDF` (Reflections & Specular) | `Specular`: `_MochieMetallicMaps`, `_MochieMetallicMultiplier`, `_MochieRoughnessMultiplier`, `_MochieSpecularStrength`, `_MochieReflectionStrength`, rendered with the engine's own highlights and reflections |

### Not converted

Each of these is reported per material when it is enabled, and the material is exported without it:

outlines, decals 0 to 3, glitter, dissolve, flipbook, emission 1 to 3, matcap 2 and 3, the second rim light,
subsurface scattering, clear coat, environmental rim, stylized reflections, pathing, mirror options, depth rim
lighting, backlight, back face colour, RGBA colour masking, detail textures, vertex options, parallax.

Not converted and not reported: UDIM discard, AudioLink, and anything an animation changes on a material at run
time. A material is exported in the state it has after the default toggles.

## 4. lilToon

A basic conversion, written from lilToon's property names and **not tried on a real lilToon avatar yet**.

| lilToon | VRC Toon |
| --- | --- |
| Render queue 2450 and up / 3000 and up | `Cutout` (with `_Cutoff`) / `Transparent` |
| `_Cull` 0 | Back faces drawn |
| `_MainTex`, `_Color` | Colour texture, `Tint`, `OpacityScale` |
| `_UseBumpMap`, `_BumpMap`, `_BumpScale` | `NormalMap` |
| `_UseShadow` | `ShadingMode` 2 with `_ShadowColor`, `_ShadowBorder`, `_ShadowBlur`, `_ShadowStrength`; flat without it |
| `_LightMinLimit`, `_LightMaxLimit` | `MinBrightness`, `LightCap` |
| `_UseEmission` | `Emission`: `_EmissionMap`, `_EmissionBlendMask`, `_EmissionColor`, `_EmissionBlend`, `_EmissionMainStrength` |
| `_UseMatCap` | `Matcap`: `_MatCapTex`, `_MatCapBlendMask`, `_MatCapColor`, and `_MatCapBlend` on the amount `_MatCapBlendMode` selects (normal, add, screen, multiply) |

Everything else (outlines, second and third shadows, rim, glitter, fur, ...) is left out.

## 5. Other shaders

Unity's Standard shader, the URP and HDRP Lit shaders, and anything unknown:

| Unity | VRC Toon |
| --- | --- |
| Render queue 2450 and up / 3000 and up | `Cutout` / `Transparent` |
| `_MainTex`, or `_BaseMap`, or `_BaseColorMap`; `_Color` or `_BaseColor` | Colour texture, `Tint`, `OpacityScale` |
| `_BumpMap`, `_BumpScale` | `NormalMap` |
| `_EMISSION` keyword with `_EmissionColor`, `_EmissionMap` | `Emission` |
| `_Metallic` with `_Glossiness` or `_Smoothness` | `Specular` |
| Lighting | A soft two-tone shadow, close to the diffuse term of a lit shader |

## 6. Textures

- A texture is **copied** as it is when nothing has to change and its file is a PNG, JPEG or TGA.
- It is **baked** to a new PNG when an alpha mask has to be merged in, when a mask's channel has to be picked or
  inverted, when it is larger than "Largest texture", or when its file format cannot be copied.
- A texture used by several materials in the same way is written once.

Baking reads the texture back through the graphics device, which is why the exporter cannot run with `-nographics`.

## 7. PhysBones

| VRChat | Exported |
| --- | --- |
| Root transform, ignore transforms, endpoint position | Yes |
| Multi-child type | Yes: ignore, first or average |
| Version 1.0 and 1.1 | Yes |
| Integration type: simplified or advanced | Yes. With "advanced", spring is the momentum and stiffness applies |
| Pull, spring / momentum, stiffness, gravity, gravity falloff, immobile (all motion or world) | Yes, with their curves |
| Radius | Yes, with its curve, in engine units |
| Limits: angle, hinge, polar, with their rotation | Yes. The runtime holds hinge and polar limits as a cone |
| Colliders: sphere, capsule, plane, inside bounds, bones as spheres | Yes |
| Grabbing, posing, stretch, squish | No |

A PhysBone whose root is a humanoid bone is skipped by the runtime: the body drives that bone.

## 8. Face

| VRChat | Exported |
| --- | --- |
| Lip sync by viseme blend shapes | The 15 morph names, in VRChat's order |
| Eyelids by blend shapes | The blink morph. When the descriptor does not name one, a blend shape called `blink`, `blinking`, `vrc.blink`, `eyes_closed` or similar is used |
| Eye bones | Their names, with the view point |
| Looking up and down blend shapes | Stored; the runtime does not use them yet |
| Jaw bone lip sync, eye look rotations | No |
