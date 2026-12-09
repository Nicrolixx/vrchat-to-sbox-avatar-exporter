# Getting started

From a VRChat avatar in Unity to the same avatar on a player in s&box, step by step, with what to check at each
stage. The steps were checked on Unity 2022.3.22f1 and s&box 26.12.08a with one avatar that uses VRCFury and Poiyomi
Toon; allow a few minutes for a first export.

## Before you start

You need:

- The Unity project of your avatar, in the state you would upload it from: Unity 2022.3, the VRChat Avatars SDK, and
  whatever the avatar uses (VRCFury, Poiyomi Toon, ...).
- An s&box project: a folder that holds a `.sbproj` file. The export goes into its `Assets/avatars/` folder.
- The right to use the avatar this way. Other players only see an avatar that ships with the game, which means
  distributing its files: check the licence of the assets it is made of.

Two precautions:

- **Close the s&box editor** while you export. Materials it asked for before they were compiled stay red until it is
  restarted.
- **Work on a copy** of the Unity project if you want it left untouched to the byte. The export never changes the
  avatar, but the VRChat build tools it runs save some assets again (menus, parameters, controllers). On the test
  avatar the 48 files saved this way kept the exact content they had.

## 1. Install the exporter

Download `VRChatToSboxAvatarExporter-<version>.unitypackage` from the
[Releases](https://github.com/Nicrolixx/vrchat-to-sbox-avatar-exporter/releases) page. In Unity: Assets > Import
Package > Custom Package, pick the file, Import.

Check: a `Tools > VRChat to s&box` menu appears, and the Console shows no compile error. The package has no
dependency, so it compiles in any Unity 2022.3 project.

The other ways to install (Package Manager from disk or from git) are in the [README](../README.md#install). Use one
way only.

## 2. Export

1. Open the scene that holds the avatar.
2. Tools > VRChat to s&box > Export Avatar.
3. Fill in the three fields:
   - **Avatar in the scene**: the object that carries the VRC Avatar Descriptor.
   - **Name in s&box**: lower case letters, digits and underscores. It becomes the folder and the file names.
   - **Project folder**: the folder of the `.sbproj` file.
4. Leave the options as they are for a first export (see [the options](../README.md#options)).
5. Press Export and wait: about two minutes for the test avatar (180,000 vertices, 46 materials).

Check the report at the end:

- The last line counts what was exported: `Exported 'Name': 28 meshes, 180216 vertices, ..., 499 bones, 83 blend
  shapes, 46 materials, 101 PhysBones.` Compare the counts with what the avatar shows in VRChat. Many more bones and
  PhysBones than expected means every outfit was exported: see
  [Troubleshooting](troubleshooting.md#the-export-contains-every-outfit-at-once).
- A line `The FX controller '...' was played to its resting state (N layers, M parameters at their default)` confirms
  that the default toggles were applied.
- `WARN` lines list, per material, the Poiyomi features that were not converted (outlines, decals, ...). The material
  is exported without them.
- `Installed ... in the s&box project` lines appear on the first export into a project: the toon shader and the
  avatar code.

What is now in the s&box project:

```
Assets/avatars/<name>/<name>.vrcav        the avatar description
Assets/avatars/<name>/<name>.vmdl, .dmx   the model
Assets/avatars/<name>/materials/*.vmat    the materials
Assets/avatars/<name>/textures/*          their textures
Assets/shaders/avatar/vrc_toon.shader     the toon shader          (first export)
Code/Avatar/*.cs                          the avatar runtime       (first export)
```

## 3. Compile in s&box

Open the project in the s&box editor. It compiles the code, then the model, the materials and the textures on its
own; a large avatar takes a minute or two.

Check:

- The code compiles. The three runtime files have no dependency on your game.
- In the asset browser, `avatars/<name>/<name>.vmdl` shows the avatar with its materials, standing in its rest pose.
- No material is a red and black checker. If all of them are, you have met the engine's material compile bug: see
  [Troubleshooting](troubleshooting.md#the-sbox-editor-cannot-compile-any-material).

## 4. Put it on a player

The package brings the rig, not the game logic: your game decides who wears what. The shortest version, for a player
whose body is a `SkinnedModelRenderer` on the engine's human skeleton:

```csharp
var avatar = ResourceLibrary.Get<VrcAvatarDefinition>( "avatars/<name>/<name>.vrcav" );
var rig = new VrcAvatarRig( avatar, bodyRenderer );

// every frame, at GameObjectSystem.Stage.FinishUpdate with an order above 0
rig.Update( hideHead: false, viewer: false, physBones: true );
```

[The s&box runtime](sbox-runtime.md) has a complete system: one rig per player, the choice synced to the other
players, the head hidden for a VR player, and a console command.

Check in play mode, in third person:

- The avatar stands where the body stood, at the body's height, and the default body is no longer drawn.
- The hands are on the body's hands: a held tool sits in the avatar's hand.
- Hair, tail and clothes swing when the player moves.
- The eyes blink, and the mouth moves when the player talks in voice chat.

## 5. Export again after a change

Export over the same name: the files are replaced. The toon shader and the runtime in the s&box project are left as
they are unless you tick "Update the toon shader and avatar code in the project", which you should do after updating
the exporter itself.

To export another outfit than the default one, either change the defaults in Unity, or untick "Apply the avatar's
default toggles" and set the scene the way you want it exported.
