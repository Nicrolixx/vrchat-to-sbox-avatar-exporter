# The avatar bundle

With `-avatarBundle <file>` on the command line, or when it uploads to an avatar server, the exporter writes the
avatar as **one binary file** instead of a folder of s&box assets. A game reads that file and builds the avatar in
memory: no engine compiler, no file per mesh, material and texture. This page specifies version 1 of the format, as
written by `Editor/BundleWriter.cs` and read by `Sbox/Code/Avatar/VrcAvatarBundle.cs`. A bundle of the test avatar
(180,235 vertices, 499 bones, 48 textures) is 81 MB.

A bundle is **not encrypted**: it is the whole avatar, readable by anyone who has this page. Protecting it is the
job of whatever stores and transports it (see [Avatar servers](avatar-server.md)). Do not leave bundle files around.

## What a bundle does not contain

No name from the Unity project. Bones are `b0`, `b1`, ..., blend shapes `m0`, `m1`, ..., and materials, meshes and
textures are only numbers. The one name kept is the avatar's display name, in the description.

## Conventions

- Integers and floats are little-endian. `f32` is an IEEE 754 single; a reader should refuse NaN and infinities.
- `string` is a `u8` length followed by that many ASCII bytes.
- Lengths are in engine units (inches). Points and directions are in the **compiled model's space**, avatar at
  rest: X forward, Y left, Z up. A Unity point `(x, y, z)` in metres is `(z, −x, y) × 39.37`.
- Quaternions are `x, y, z, w`.

## File layout

```
header            16 bytes
section table     20 bytes per section
section data
```

| Offset | Type | Field |
| --- | --- | --- |
| 0 | 8 bytes | `VRBXAVTR` |
| 8 | u16 | Format version: 1 |
| 10 | u16 | Number of sections |
| 12 | u32 | 0 |

Each section table entry:

| Offset | Type | Field |
| --- | --- | --- |
| 0 | 4 bytes | Tag: `INFO`, `SKEL`, `MATS`, `GEOM` or `TEXS` |
| 4 | u32 | Compression: 0 stored as it is, 1 raw DEFLATE |
| 8 | u32 | Size in the file |
| 12 | u32 | Size once unpacked |
| 16 | u32 | Offset in the file |

The exporter writes the five sections in the order above, all deflated. A tag appears once.

## INFO

UTF-8 JSON: the avatar description, with the same fields as the `.vrcav` file ([File formats](file-formats.md)),
except that there is no model path and that every bone and blend shape is named by its number (`b12`, `m37`).

## SKEL

```
u16 bone count
per bone:
    i16  parent (-1 for a root; a parent always comes before its children)
    f32 × 3  position
    f32 × 4  rotation
```

Positions and rotations are the bone's rest transform **in model space**, not relative to its parent.

## MATS

```
u16 material count
per material:
    string  shader ("shaders/avatar/vrc_toon.shader")
    u16     entry count
    per entry:
        u8      kind
        string  key
        f32 × 4 value
        i16     texture
```

| Kind | Meaning | Value |
| --- | --- | --- |
| 0 | Shader feature (`F_NORMAL_MAP`...) | `x` is the integer value |
| 1 | Float | `x` |
| 2 | Integer | `x` |
| 3 | Boolean | `x` is 0 or 1 |
| 4 | Vector or colour | `x, y, z, w` |
| 5 | Texture | `texture` is an index into TEXS, or -1: then the texture is one pixel of the colour in the value |

`texture` is -1 for every kind but 5. The keys are the parameters of the VRC Toon material, listed in
[File formats](file-formats.md); a texture's key is the shader's texture name (`ColorMap`, not `TextureColor`).

A reader must not trust the shader name or the keys: the bundle may come from someone else's machine. The reader in
this package draws every bundle with its one toon shader and only accepts keys made of letters, digits and
underscores.

## GEOM

The meshes are cut into **parts**. A part is drawn with one material and is skinned to at most 256 bones, because a
model built in code by the engine takes one byte per bone index.

```
u16 part count
per part:
    u16  material
    u16  palette size (1 to 256)
    u32  vertex count
    u32  index count (a multiple of 3)
    u16  morph count
    u16  0
    u16 × palette size        the skeleton bone of each palette slot
    f32 × 3 × vertex count    positions
    f32 × 3 × vertex count    normals
    f32 × 4 × vertex count    tangents (w is the bitangent's sign)
    f32 × 2 × vertex count    texture coordinates (V down)
    u8  × 4 × vertex count    palette slots
    u8  × 4 × vertex count    weights (they add up to 255)
    u32 × index count         triangles
    per morph:
        u16  morph number (the "m" name is made from it)
        u16  0
        u32  delta count
        u32 × delta count      vertex of each delta
        f32 × 3 × delta count  position deltas
        f32 × 3 × delta count  normal deltas
```

The arrays of a part come one after the other, not interleaved: all positions, then all normals, and so on. Morphs
are sparse: only the vertices a blend shape moves are listed.

## TEXS

```
u16 texture count
per texture (16 bytes):
    u16  width
    u16  height
    u8   format: 1 RGBA8888, 2 BC7
    u8   mip count
    u8   1 when the texture is sRGB (colour), 0 when it is linear (masks, normal maps)
    u8   0
    u32  data length
then the data of every texture, in the same order
```

A texture's data is its whole mip chain, **largest mip first**. s&box's runtime texture API wants the opposite
order, which the reader takes care of. The exporter writes BC7 for everything it can compress.

## Limits of the reader

The reader in this package refuses a bundle that goes past these, before making anything from it:

| | Limit |
| --- | --- |
| Bones | 4,096 |
| Materials | 512 |
| Parts | 1,024 |
| Textures | 512, each at most 8,192 pixels a side |
| Blend shapes | 4,096 |
| Vertices | 4,000,000 |
| Indices | 24,000,000 |
| A section, unpacked | 1 GiB |

Every index (bone, material, texture, vertex, palette slot) is checked against what the file holds.

## Building it in a game

`Sbox/Code/Avatar/VrcAvatarBundle.cs` and `VrcAvatarBuilder.cs`, installed with the rest of the runtime:

```csharp
var bytes = await FileSystem.Data.ReadAllBytesAsync( "avatar.vrcbundle" );
var bundle = await GameTask.RunInThreadAsync( () => VrcAvatarBundle.Read( bytes ) );   // throws VrcBundleException
var avatar = await VrcAvatarBuilder.BuildAsync( bundle, "a key of your own" );          // main thread, over frames
var rig = new VrcAvatarRig( avatar, player.Body );
// ...
avatar.Release();   // once nothing wears it: frees its textures
```

The reader groups the parts into as few models as it can, each with at most 256 bones (the test avatar becomes two);
`VrcAvatarRig` poses all of them from one skeleton. On the test avatar reading takes 0.6 s on a worker thread and
building 0.1 s.
