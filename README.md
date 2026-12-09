# VRChat to s&box Avatar Exporter

A Unity editor tool that exports a VRChat avatar to an [s&box](https://sbox.game) project: one window, one button.
It converts the model, the **Poiyomi Toon** materials, the **PhysBones** and the visemes, and it builds the avatar
the way a VRChat upload does, so what **VRCFury** adds is exported too. The package also carries the s&box side: a
toon shader for the Borealis renderer and the code that puts the avatar on a player's body.

Your avatar and your Unity project are not modified: the export works on a copy.

> [!IMPORTANT]
> **State of version 0.1.0.** Checked with one avatar (VRCFury, Poiyomi Toon, 101 PhysBones) on Unity 2022.3.22f1
> and s&box 26.12.08a, on a flat screen, in the s&box editor's play mode. Not tested yet: a VR headset, a second
> player, a real lilToon avatar. Expect rough edges and read [Known limits](#known-limits).

## Contents

- [What you get](#what-you-get)
- [Requirements](#requirements)
- [Install](#install)
- [Export an avatar](#export-an-avatar)
- [Options](#options)
- [Command line](#command-line)
- [What is converted](#what-is-converted)
- [In s&box](#in-sbox)
- [Bundles and avatar servers](#one-file-instead-of-a-folder-bundles-and-avatar-servers)
- [Known limits](#known-limits)
- [Documentation](#documentation)
- [Licence and credits](#licence-and-credits)

## What you get

The export writes these files into `<s&box project>/Assets/avatars/<name>/`:

| File | What it is |
| --- | --- |
| `<name>.dmx`, `<name>.vmdl` | The model: every mesh, the skeleton, the skin weights and the blend shapes (as morphs) |
| `materials/*.vmat` | One material per Unity material, on the VRC Toon shader |
| `textures/*` | The textures the materials use: copied as they are, or baked when a mask, an alpha mask or a size limit applies |
| `<name>.vrcav` | The avatar: humanoid bone map, view point, visemes, blink morph, PhysBones and their colliders |

The first export into a project also installs the VRC Toon shader (`Assets/shaders/avatar/vrc_toon.shader`) and the
avatar runtime (`Code/Avatar/`), when they are not there yet.

Numbers from the test avatar: 28 meshes, 180,216 vertices, 499 bones, 83 blend shapes, 46 materials and 101
PhysBones exported in about two minutes; in game, one avatar with its PhysBones costs 0.2 ms per frame.

## Requirements

- **Unity 2022.3** (the version VRChat uses) with the **VRChat Avatars SDK** and your avatar, as for an upload.
- An **s&box project** to export into: a folder with a `.sbproj` file.
- Nothing else. VRCFury, NDMF and Poiyomi are found by name when they are installed; none of their code is part of
  this package, and the package compiles without them.

## Install

Pick **one** of the three (two copies in the same project conflict):

1. **`.unitypackage`** (the simple way). Download `VRChatToSboxAvatarExporter-<version>.unitypackage` from the
   [Releases](https://github.com/Nicrolixx/vrchat-to-sbox-avatar-exporter/releases) page, then in Unity:
   Assets > Import Package > Custom Package. It lands in `Assets/VRChatToSboxAvatarExporter/`.
2. **Package Manager, from disk.** Clone or download this repository, then Window > Package Manager > + > Add
   package from disk, and pick its `package.json`.
3. **Package Manager, from git.** Window > Package Manager > + > Add package from git URL:
   `https://github.com/Nicrolixx/vrchat-to-sbox-avatar-exporter.git`. This repository has the layout the Package
   Manager expects, but this way of installing was not tried yet.

To update a `.unitypackage` install, import the newer file over the old one.

## Export an avatar

1. Open the scene that holds your avatar.
2. **Tools > VRChat to s&box > Export Avatar**.
3. Pick the avatar (the object with the VRC Avatar Descriptor), a name (lower case: it becomes the folder and file
   name) and the s&box project's folder.
4. Press **Export**. The report lists what was converted and, per material, what was left out.
5. Open the project in the s&box editor: it compiles the model and the materials.

Then wear it in your game: see [In s&box](#in-sbox).

Step by step, with what to check at each stage: [Getting started](Documentation~/getting-started.md).

## Options

| Option | Default | Effect |
| --- | --- | --- |
| Build the avatar like an upload | on | Runs VRCFury, NDMF plugins and the other VRChat build hooks on the copy, through the VRChat SDK's own entry point, so what they add, merge or link is exported |
| Let avatar optimizers run | off | d4rk Avatar Optimizer, AAO and TexTransTool merge meshes and rewrite shaders, which hides the Poiyomi properties from the conversion. Off removes their components from the copy |
| Apply the avatar's default toggles | on | Plays the FX controller for a few seconds with every parameter at its default (from the expression parameters), so objects, blend shapes and material slots end where a fresh load of the avatar in VRChat leaves them. Off exports everything that is enabled in the scene |
| Export blend shapes | on | Visemes, blinking and every other blend shape, as morphs |
| Take a picture of the avatar | on | A 512×512 picture of the built avatar, arms lowered, that a game shows in its menus: `thumbnail.png` beside the avatar in an s&box project, or a JPEG sent to the avatar server after the upload. A picture that cannot be taken or sent is a warning, never a failed export |
| Largest texture | 2048 | Larger textures are scaled down |
| Update the toon shader and avatar code in the project | off | Replaces the shader and `Code/Avatar/` in the s&box project with this package's copies when they differ. Off, they are only installed when missing |

## Command line

```
Unity.exe -batchmode -projectPath <unity project> -executeMethod VRChatToSbox.BatchExport.Run
    -avatarScene "Assets/Scene.unity" -avatarObject "Avatar name" -avatarOut "<s&box project folder>"
    [-avatarName name] [-avatarReport report.txt] [-avatarNoBuild] [-avatarNoToggles] [-avatarOptimizers]
    [-avatarMaxTexture 2048] [-avatarUpdateProjectFiles] [-avatarNoPicture] [-logFile export.log]
```

Do not add `-nographics`: textures are read back through the graphics device. Every argument is described in
[Command line](Documentation~/command-line.md).

## What is converted

| Area | Converted | Not converted |
| --- | --- | --- |
| **Model** | Skinned and static meshes of enabled renderers, the skeleton, up to four bone weights per vertex, normals, the first UV channel, blend shapes | Vertex colours, the second UV channel, objects tagged EditorOnly |
| **Poiyomi Toon** 10.x (9.x as a fallback), locked or not | Rendering mode and culling, colour and texture, alpha mask, UV tiling and offset, colour adjust and hue shift, normal map, shading (ramp, multilayer math, flat), light floor and cap, emission 0, rim lighting (Poiyomi style), matcap 0 and 1, reflections and specular | Outlines, decals, glitter, dissolve, flipbook, emission 1 to 3, matcap 2 and 3, second rim, subsurface scattering, clear coat, environmental rim, stylized reflections, pathing, mirror options, depth rim, backlight, back face colour, RGBA colour masking, detail textures, vertex options, parallax, UDIM discard, AudioLink, anything animated at run time |
| **lilToon** (not tried on a real avatar) | Colour and texture, normal map, first shadow, light limits, emission, matcap | Everything else |
| **Other shaders** | Colour and texture, opacity, normal map, emission, metallic and smoothness | Everything else |
| **PhysBones** | Root, ignored transforms, endpoint, pull, spring or momentum, stiffness, gravity and falloff, immobile, radius, angle limits, every curve, sphere, capsule and plane colliders | Grabbing, posing, stretch and squish |
| **Face** | The 15 visemes and the blink blend shape, as morphs | Eye look blend shapes are stored but not used yet |
| **VRCFury, NDMF** | Everything they build into the avatar: armature links, toggles, full controllers | |

The property by property mapping is in the [Conversion reference](Documentation~/conversion-reference.md).

## In s&box

The package installs six source files and one shader in the s&box project:

| File | Role |
| --- | --- |
| `Code/Avatar/VrcAvatarDefinition.cs` | The `.vrcav` game resource |
| `Code/Avatar/VrcAvatarRig.cs` | One worn avatar: retargeting onto the player's body, arm IK, eye anchoring, head hiding, blinking and lip sync |
| `Code/Avatar/VrcAvatarBody.cs` | What a rig wears: a compiled avatar, or one built in memory from a bundle |
| `Code/Avatar/VrcPhysBoneChain.cs` | The PhysBone simulation |
| `Code/Avatar/VrcAvatarBundle.cs`, `VrcAvatarBuilder.cs` | Read an avatar bundle and build it in memory |
| `Assets/shaders/avatar/vrc_toon.shader` | The toon surface shader the materials use |

The rig works on a body that uses the engine's human skeleton (`models/citizen_human/human.vmdl`): your game keeps
animating that body as it does today, the rig hides it and lays the avatar's skeleton on it every frame.

```csharp
var definition = ResourceLibrary.Get<VrcAvatarDefinition>( "avatars/myavatar/myavatar.vrcav" );
var avatar = VrcAvatarBody.From( definition );               // once per avatar, shared by the players who wear it
var rig = new VrcAvatarRig( avatar, bodyRenderer );          // bodyRenderer: the player's SkinnedModelRenderer

// every frame, at GameObjectSystem.Stage.FinishUpdate, after the engine's own animation (order > 0):
rig.Update( hideHead: isLocalVrPlayer, viewer: bodyIsHiddenFromItsOwner, physBones: true );

rig.Destroy();                                               // gives the body back
```

A complete system (one rig per player, the choice synced over the network, a console command) is in
[The s&box runtime](Documentation~/sbox-runtime.md).

## One file instead of a folder: bundles and avatar servers

The export can also write the avatar as **one binary bundle** that a game builds in memory, with no file per mesh,
material and texture and no engine compiler: `-avatarBundle <file>` on the command line. And it can send that bundle
straight to an **avatar server**, a web service a game uses so that players see each other's avatars without having
their files: the window's **Avatar server** tab, or `-avatarServer <address>`. Unity is linked to your account on the
server with a code you type in the game; the exporter never sees a Steam login.

This part is newer than the rest: the bundle and the command-line upload were run with the test avatar against one
server on the same machine; the window's tab compiles but was not clicked through. The package does not include a
server. See [The avatar bundle](Documentation~/bundle-format.md) and [Avatar servers](Documentation~/avatar-server.md).

## Known limits

- **Not tested in VR yet**, nor with two players. See the status note at the top.
- On s&box 26.12.08a the s&box editor cannot compile any material on a retail install until the engine's legacy
  shader headers are written to disk. This is an engine bug, not specific to avatars; the workaround is in
  [Troubleshooting](Documentation~/troubleshooting.md#the-sbox-editor-cannot-compile-any-material).
- Export while the s&box editor is closed. Materials exported while it runs can show as red checkers until the editor
  is restarted.
- The avatar is sized so that its view point comes to the player's eye height, and it hangs from its eyes: with
  proportions far from the default body's, the feet float or sink slightly. There is no leg IK on the avatar.
- Other players see your avatar only if their copy of the game has its files: an avatar has to ship with the game.
  Only export and share avatars you have the right to.
- A PhysBone's motion is close to VRChat's, not identical.
- The build tools may save some assets of the Unity project again (menus, parameters, controllers) with the content
  they already had. On the test avatar the 48 files saved this way were byte for byte what they were before. Work on
  a copy of the project if that matters to you.

## Documentation

| Page | What you find there |
| --- | --- |
| [Getting started](Documentation~/getting-started.md) | From the Unity project to the avatar on a player, step by step |
| [Conversion reference](Documentation~/conversion-reference.md) | What each Poiyomi, lilToon and PhysBone property becomes, and how the model is written |
| [File formats](Documentation~/file-formats.md) | The exported files: the `.vrcav` field by field, the model, the toon material's parameters |
| [The s&box runtime](Documentation~/sbox-runtime.md) | The rig's API, how a frame goes, a complete avatar system, performance |
| [Command line](Documentation~/command-line.md) | Batch exports |
| [The avatar bundle](Documentation~/bundle-format.md) | The one-file format, byte by byte, and how a game builds it |
| [Avatar servers](Documentation~/avatar-server.md) | Uploading from the window and the command line, what is kept on your machine, the requests |
| [Troubleshooting](Documentation~/troubleshooting.md) | Symptoms, causes and fixes |
| [Development](Documentation~/development.md) | Repository layout, building the `.unitypackage`, testing a change, releasing |
| [Changelog](CHANGELOG.md) | What changed in each version |

## Licence and credits

[MIT](LICENSE.md), Copyright (c) 2026 frenchcorner.

- The VRC Toon shader follows the maths of the [Poiyomi Toon Shader](https://github.com/poiyomi/PoiyomiToonShader)
  (MIT, Copyright (c) 2026 Poiyomi Labs). Its licence is reproduced in
  [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
- VRCFury, NDMF and the VRChat SDK are not included and none of their code is copied: the exporter calls them, when
  they are installed, through the VRChat SDK's public build entry point.
- The exporter was made for a VR fork of s&box's Sandbox game mode, in which players wear their VRChat avatar with
  full-body tracking.

This project is not affiliated with VRChat, Facepunch, Poiyomi or VRCFury.
