# Troubleshooting

Problems met with the exporter and the runtime so far, by symptom, with their cause and what to do. All of them were
seen on Unity 2022.3.22f1 and s&box 26.12.08a.

## In Unity

### The Tools > VRChat to s&box menu does not appear

The package did not compile. Look at the Console: a compile error anywhere in the project stops every editor script
from loading. The exporter itself has no dependency and compiles in an empty Unity 2022.3 project. If the exporter is
installed twice (once in `Assets/` from the `.unitypackage`, once through the Package Manager), remove one copy.

### The export contains every outfit at once

Far more bones, meshes and PhysBones than the avatar shows in VRChat. The scene of a VRCFury avatar shows everything;
the default look only exists once the FX animator has run. Keep "Apply the avatar's default toggles" on, and check
the report for the line `The FX controller '...' was played to its resting state`. If the line is missing, the
avatar descriptor has no custom FX controller, and the scene is exported as it is.

### A Poiyomi effect is missing in s&box

Not every Poiyomi feature has a counterpart. The report lists the unconverted features per material, and the
[Conversion reference](conversion-reference.md#not-converted) has the full list.

### The batch export fails, or textures come out empty

Unity was started with `-nographics`. Textures are read back through the graphics device; remove the switch.

### Assets of the Unity project are marked as changed after an export

The VRChat build hooks save some assets again (menus, parameters, controllers). On the test avatar their content was
unchanged, byte for byte. Work on a copy of the project if it matters.

### "It looks like another Unity instance is running with this project open"

A batch export cannot run while the Unity editor has the same project open. Close it first.

## In the s&box editor

### The s&box editor cannot compile any material

Every material compile fails with `FileNotFoundException: ...\core\shaders\legacy\common\features.hlsl`, stock
materials included, and new materials show as red and black checkers.

This is an engine bug of s&box 26.12.08a on a retail install, not something the avatar does: the legacy shader
headers ship embedded in the engine and `core/shaders/legacy/` is an empty folder; shader compilation reads the
embedded copy, but the material compiler checks the same paths on disk. Materials that are already compiled keep
working, which is why it goes unnoticed until a new material has to be built.

Workaround, with the editor open:

1. List the files of `game/core/shaders/legacy` in Facepunch's `sbox-public` repository at your engine's version
   (133 files for 26.12.08).
2. From an editor script, write `Borealis.Slang.LegacyShaders.EmbeddedText( path )` to
   `<s&box install>/core/shaders/legacy/<path>` for each of them. The text is the engine's own.
3. Let the editor compile the materials.
4. Delete the files again, so the install is as Steam delivered it.

A later engine version may have fixed this; try a plain compile first.

### New materials are red checkers although the compile worked

The avatar was exported while the s&box editor was running. The editor asked for the new materials before their
compiled files existed and keeps its error material for those paths; recompiling the asset does not release it.
Restart the editor. To avoid it, export with the editor closed.

## In game

### Chains, piercings or other cutout parts are missing, and nothing shines

Seen with an export made by version 0.1.0. A material slot without a texture was written as a colour in the `.vmat`
(`TextureColor "[1 1 1 1]"`), and on s&box 26.12.08a a colour in a texture slot compiles to a nearly black, nearly
transparent pixel: a cutout material without a main texture disappears, and the specular, rim light and matcap masks
read as zero.

Export the avatar again with a later version, which writes a small image of the colour instead, and let the s&box
editor recompile the materials.

### The game does not compile after updating the package

`VrcAvatarRig` now takes a `VrcAvatarBody`. Turn on "Update the toon shader and avatar code in the project" for one
export so that all six files are current, then replace `new VrcAvatarRig( definition, body )` with
`new VrcAvatarRig( VrcAvatarBody.From( definition ), body )`.

### Part of the avatar stays in its rest pose while the rest follows the body

A jacket, a cap or a pair of trousers stuck in a T pose, standing inside the moving avatar. Those meshes are drawn
with the engine's error material, which is not skinned: the bones are fine. Fix the material, see "New materials are
red checkers" above.

### I do not see my avatar

In first person the avatar is hidden together with the body, and with `hideHead` your own head is collapsed. Switch
to third person to look at it.

### The feet float above the ground or sink into it

The avatar hangs from its eyes and is scaled to the player's eye height. When its leg proportions differ from the
default body's, the feet end slightly off. There is no leg IK on the avatar yet.

### Another player does not see my avatar

Their copy of the game does not have the avatar's files. An avatar has to ship with the published game.

### Hair, tail and clothes are stiff

PhysBones are off (`physBones` false in `VrcAvatarRig.Update`), or the avatar is more than 1,500 units from the
camera, where the simulation is paused.

### The mouth does not move with the engine's lip sync

On s&box 26.12.08a `Model.Morphs.GetVisemeMorph` returns 0 for the `viseme_*` frames declared in the model, so the
engine's own lip sync does nothing. The rig sets the viseme morphs itself from `Voice.Visemes`; make sure it is
updated every frame and that the avatar has viseme blend shapes (`Visemes` in the `.vrcav`).

### The avatar does not follow the body exactly

Check when the rig is updated. It must run at `GameObjectSystem.Stage.FinishUpdate` with an order above 0: the
engine animates at `Stage.UpdateBones`, moves interpolated objects, then finishes the bones at `Stage.FinishUpdate`
order 0. A rig updated earlier copies a pose the engine has not finished.

### A code change made during play mode misbehaves

Seen when the runtime was hotloaded into a running session after the fields of a class changed. Stop and restart
play mode.
