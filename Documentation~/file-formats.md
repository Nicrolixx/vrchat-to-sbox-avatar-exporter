# File formats

What the avatar exporter writes into an s&box project and what each file contains: the `.vrcav` avatar description field by field, the model files, and the parameters of the VRC Toon material. Read this to check an export by hand, to edit a value after exporting, or to write another tool that produces the same files. The fields are those of `VrcAvatarDefinition.cs` and `vrc_toon.shader` in version 0.1.0.

## Folder layout

```
<s&box project>/Assets/
├── avatars/<name>/
│   ├── <name>.vrcav          the avatar description (JSON game resource)
│   ├── <name>.vmdl           the model description, points at the .dmx
│   ├── <name>.dmx            meshes, skeleton, weights and blend shapes (Valve DMX, text)
│   ├── materials/*.vmat      one material per Unity material
│   ├── textures/*            the textures the materials use
│   └── thumbnail.png         a 512×512 picture of the avatar for a game's menus (unless turned off)
└── shaders/avatar/vrc_toon.shader   installed by the first export
```

The s&box editor compiles each file into a `_c` file beside it (`<name>.vmdl_c`, `*.vmat_c`, ...). The test avatar's 69 MB `.dmx` compiles to a 7 MB `.vmdl_c`.

## Units and axes

- Lengths and points are in engine units (inches): Unity metres × 39.37.
- Points and directions in the `.vrcav` are in the **compiled model's space**, avatar at rest: X forward, Y left, Z up. A Unity point `(x, y, z)` becomes `(z, −x, y) × 39.37`.
- The `.dmx` itself is written Z up with the character facing −Y, `(−x, −z, y) × 39.37`; ModelDoc turns the model to face +X when it compiles.
- Vectors are written as text, `"x,y,z"`.

## The `.vrcav` file

A JSON game resource (asset type "VRChat Avatar", class `VrcAvatarDefinition`).

| Field | Type | Meaning |
| --- | --- | --- |
| `Model` | path | The `.vmdl`, relative to `Assets` |
| `DisplayName` | text | The avatar object's name in Unity, to show in a menu |
| `ExporterVersion` | text | Version of the exporter that wrote the file |
| `ViewPosition` | vector | VRChat's view point: where the eyes are. Its height sets the avatar's size against the player's |
| `Bones` | map | Unity humanoid bone name (`Hips`, `LeftUpperArm`, `RightIndexProximal`, ...) to the avatar's bone name |
| `RestPositions` | map | Where a few bones should be in the compiled model, to detect a model that came out turned or scaled |
| `LeftEye`, `RightEye` | text | The eye bones |
| `Visemes` | list of 15 | The morph of each lip sync viseme, in VRChat's order (`sil`, `PP`, `FF`, `TH`, `DD`, `kk`, `CH`, `SS`, `nn`, `RR`, `aa`, `E`, `ih`, `oh`, `ou`); an empty string where the avatar has none |
| `BlinkMorph` | text | The morph that closes the eyelids. From the avatar descriptor's eyelid settings, or guessed from the names (`blink`, `blinking`, `vrc.blink`, `eyes_closed`, ...) |
| `LookUpMorph`, `LookDownMorph` | text | Eyelid morphs for looking up and down. Stored, not used by the runtime yet |
| `Morphs` | list | Every morph of the model |
| `PhysBones` | list | See below |
| `Colliders` | list | See below |

Morph names contain letters and digits only: `vrc.v_aa` is stored as `vrcVAa`, because the model format reads an underscore as a combination of two morphs.

### A PhysBone

The values are VRChat's own. A `...Curve` field is `null` or a list of samples that scale its value along the chain, from the root (first sample) to the tips (last).

| Field | Meaning |
| --- | --- |
| `Name` | The PhysBone object's name |
| `Root` | The bone the chain starts at. Everything under it belongs to the chain |
| `Ignore` | Bones under the root that are left out, with what is under them |
| `Version` | `0` for PhysBone 1.0, `1` for 1.1 |
| `Advanced` | The advanced integration: `Spring` is then the momentum, and `Stiffness` applies |
| `MultiChild` | What a root with several children does: `Ignore`, `First` or `Average` |
| `Endpoints` | For each last bone of the chain, where its tip is from the bone, when the PhysBone has an endpoint position |
| `Pull`, `Spring`, `Stiffness`, `Gravity`, `GravityFalloff`, `Immobile` (+ `...Curve`) | As in VRChat's inspector |
| `ImmobileWorld` | Immobile type "World" instead of "All Motion" |
| `Radius` (+ `RadiusCurve`) | Collision radius, in engine units |
| `LimitType` | `None`, `Angle`, `Hinge` or `Polar`. The runtime holds hinge and polar limits as a cone |
| `MaxAngleX`, `MaxAngleZ` (+ `...Curve`) | Limit angles, in degrees |
| `LimitRotation` | VRChat's limit rotation, in degrees, as set in Unity |
| `Colliders` | Indices into the avatar's `Colliders` list |

Not exported: grabbing, posing, stretch and squish.

### A collider

| Field | Meaning |
| --- | --- |
| `Name` | The collider object's name |
| `Bone` | The bone it follows |
| `Shape` | `Sphere`, `Capsule` or `Plane` |
| `Radius` | Sphere or capsule radius |
| `Height` | A capsule's whole length, caps included |
| `Position` | Its centre |
| `Axis` | The capsule's direction, or the plane's normal |
| `InsideBounds` | Keeps bones inside the shape instead of outside |
| `BonesAsSpheres` | Collides the bones as spheres rather than capsules |

## The model

- `<name>.dmx` is Valve DMX in text form (`keyvalues2`, model format 22), modelled on the engine's `citizen_head.dmx`. It holds every mesh, the skeleton (unit scale, parents first), up to four bone weights per vertex, normals, the first UV channel, and the blend shapes as sparse delta states (only the vertices a shape moves).
- `<name>.vmdl` points at the `.dmx`, lists the materials, and declares the engine's `viseme_*` morph frames. On s&box 26.12.08a the engine does not pick those frames up (`Model.Morphs.GetVisemeMorph` returns 0), so the runtime sets the viseme morphs itself from the `.vrcav`.
- FBX is not used: Unity's FBX exporter merges vertices that share a position, which breaks the blend shapes of closed lips and eyelids, and writes every blend shape at full size.

## The materials

Each `.vmat` is a text file with one `Layer0` block that names the shader `shaders/avatar/vrc_toon.shader` and sets its switches, numbers and textures. A shader parameter `Name` appears in the file as `F_NAME` for a feature switch, `g_flName` for a number, `g_vName` for a colour or vector, `g_nName` for a choice, `g_bName` for a yes/no, and `TextureName` for a texture, which is either a path or a constant colour such as `"[1 1 1 1]"`. For example:

```
Layer0
{
	shader "shaders/avatar/vrc_toon.shader"
	F_MORPH_SUPPORTED 1
	F_CUTOUT 1
	g_flAlphaCutoff "0.5"
	TextureColor "avatars/<name>/textures/body.png"
	g_nShadingMode "1"
	TextureRamp "avatars/<name>/textures/ramp.png"
	F_RIM 1
	g_flRimWidth "0.8"
}
```

The shader's parameters, by group, with their defaults:

| Group | Parameters |
| --- | --- |
| Rendering | `Cutout` and `Transparent` (features), `AlphaCutoff` 0.5, `OpacityScale` 1. Back faces are drawn with the engine's `F_RENDER_BACKFACES`; `F_MORPH_SUPPORTED` is set on every avatar material |
| Color | Colour texture (RGBA), `Tint`, `TexCoordScale`, `TexCoordOffset` |
| Color Adjust (feature `ColorAdjust`) | `HueShift` 0 to 1, `HueShiftHsv` (off: the shift is done in OKLab), `Saturation` and `Brightness` (0 leaves them as they are), `Gamma` 1 |
| Normal (feature `NormalMap`) | Normal texture, `BumpScale` 1 |
| Shading | `ShadingMode`: 0 flat, 1 ramp texture, 2 two-tone. Ramp texture and `RampOffset` for mode 1; `ShadowColor`, `ShadowBorder` 0.5 and `ShadowBlur` 0.1 for mode 2; `ShadowStrength` 1, `ShadowTint` |
| Lighting | `MinBrightness` 0.05, `LightCap` 1.5, `AmbientNormalInfluence` 0.25, `ReceiveShadows` 0.5 |
| Emission (feature `Emission`) | Emission texture and mask, `EmissionColor` (linear), `EmissionStrength`, `EmissionBaseColorMix` |
| Rim (feature `Rim`) | `RimColor`, `RimAlpha`, mask texture, `RimWidth` 0.8, `RimBlur` 0.65, `RimPower` 1, `RimLinear`, `RimBlendMode` (0 add, 1 replace, 2 multiply, 3 mixed, 4 screen), `RimBlendStrength`, `RimBaseColorMix`, `RimBrightness`, `RimEmission`, `RimShadowMask`, `RimInvert` |
| Matcap, Matcap 2 (features `Matcap`, `Matcap2`) | Matcap texture and mask, `MatcapColor`, `MatcapAlpha`, `MatcapBorder` 0.5, `MatcapIntensity` 1, the blend amounts `MatcapReplace`, `MatcapMultiply`, `MatcapAdd`, `MatcapScreen`, `MatcapMixed`, and `MatcapEmission`; `MatcapLightMask` on the first only. The second uses the same names with `Matcap2` |
| Specular (feature `Specular`) | Metallic and smoothness texture, `Metallic`, `Smoothness` 0.5, `SpecularStrength` 1, `ReflectionStrength` 1: the engine's own highlights and reflections |

What Poiyomi property feeds each parameter, and which Poiyomi features have no equivalent, is in the [Conversion reference](conversion-reference.md) and, per material, in the export report.

Textures are copied as they are when nothing has to change. They are baked to a new file when an alpha mask has to be merged into the colour texture, when a mask is used without a colour texture (it is then baked over white), or when the texture is larger than the size limit.
