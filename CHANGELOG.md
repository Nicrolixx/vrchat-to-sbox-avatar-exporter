# Changelog

All notable changes to the VRChat to s&box Avatar Exporter. Versions follow [semantic versioning](https://semver.org).

## Unreleased

The bundle and the command-line upload were run with the test avatar against one avatar server on the same machine.
The window's Avatar server tab compiles but was not clicked through.

### Exporter (Unity)

- **Avatar bundle**: `-avatarBundle <file>` writes the avatar as one binary file (skeleton, materials, geometry, BC7
  textures, description) that a game builds in memory. Names from the Unity project are replaced by numbers. Format
  in `Documentation~/bundle-format.md`.
- **Upload to an avatar server**: a second tab in the export window and `-avatarServer <address>` on the command
  line. Unity is linked to a player's account with a code typed in the game; the upload token is kept in the editor
  preferences. See `Documentation~/avatar-server.md`.
- Fixed: a texture slot without a texture was written as a colour in the `.vmat`, which s&box compiles to a nearly
  black, nearly transparent pixel. Cutout parts without a main texture vanished and masks read as zero (no specular,
  rim light or matcap). The exporter now writes a 4×4 PNG of the colour. Export again to get the fix.
- Tangents are made perpendicular to their normals.
- **Picture of the avatar**: each export takes a 512×512 picture of the built avatar, arms lowered, for a game's
  menus. It is written as `thumbnail.png` beside the avatar, or sent to the avatar server after the upload
  (`PUT /v1/avatars/{id}/thumbnail`, JPEG). "Take a picture of the avatar" in the window, `-avatarNoPicture` on the
  command line. Checked in batch mode with the test avatar, both ways.

### s&box runtime

- **Breaking:** `VrcAvatarRig` now takes a `VrcAvatarBody` instead of a `VrcAvatarDefinition`: use
  `new VrcAvatarRig( VrcAvatarBody.From( definition ), body )`. `SceneModel` became `SceneModels`. Turn on "Update
  the toon shader and avatar code in the project" for one export to get the new files, then adapt your call.
- New `VrcAvatarBody` and `VrcAvatarInfo`: an avatar as the rig wears it, compiled or built in memory.
- New `VrcAvatarBundle` (reads and checks a bundle) and `VrcAvatarBuilder` (makes its textures, materials and
  models in memory, as several models of at most 256 bones that share one skeleton).

## 0.1.0 - 2026-12-09

First public release. Checked with one avatar (VRCFury, Poiyomi Toon, 101 PhysBones) on Unity 2022.3.22f1 and s&box
26.12.08a, on a flat screen. Not tested in a VR headset or with a second player.

### Exporter (Unity)

- Export window (Tools > VRChat to s&box > Export Avatar) and batch entry point (`VRChatToSbox.BatchExport.Run`).
- The avatar is copied and built like a VRChat upload (VRCFury, NDMF and the other build hooks, through the VRChat
  SDK's entry point); the avatar in the scene is not modified.
- The FX controller is played to its resting state with the expression parameters at their defaults, so the exported
  outfit is the avatar's default one.
- Model written as Valve DMX with sparse blend shapes, and a `.vmdl` that points at it.
- Poiyomi Toon 10.x (9.x as a fallback), locked or not, converted to the VRC Toon shader: rendering mode, colour,
  alpha mask, colour adjust and hue shift, normal map, ramp or two-tone shading, light floor and cap, emission, rim
  lighting, two matcaps, reflections and specular. lilToon and other shaders get a basic conversion.
- PhysBones and their colliders, visemes and the blink blend shape written to the `.vrcav` avatar description.
- Installs from a `.unitypackage` (into `Assets/`) or through the Package Manager (into `Packages/`).

### s&box runtime

- `vrc_toon.shader`: a Slang surface shader for the Borealis renderer that follows Poiyomi Toon 10.0.32's maths.
- `VrcAvatarDefinition`, `VrcAvatarRig` (retargeting, arm IK, eye anchoring, head hiding, blinking, lip sync) and
  `VrcPhysBoneChain` (PhysBone simulation).
