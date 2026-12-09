# Changelog

All notable changes to the VRChat to s&box Avatar Exporter. Versions follow [semantic versioning](https://semver.org).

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
