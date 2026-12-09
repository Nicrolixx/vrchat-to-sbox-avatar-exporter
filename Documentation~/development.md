# Development

How the repository is laid out, how to test a change, how the `.unitypackage` is built and how a version is
released. For people who change the exporter or the runtime.

## Layout

The repository root is the Unity package itself, so the Package Manager can install it from the git URL.

| Path | What it is |
| --- | --- |
| `package.json` | The package manifest (`com.frenchcorner.vrchat-to-sbox-avatar-exporter`) |
| `Editor/` | The exporter. One assembly, `VRChatToSbox.Editor`, editor only, no reference |
| `Sbox/` | The files installed in the s&box project, each with a `.txt` suffix: `Assets/shaders/avatar/vrc_toon.shader.txt` and `Code/Avatar/*.cs.txt` |
| `Documentation~/` | These pages. Unity ignores folders whose name ends with `~` |
| `Tools~/build_unitypackage.py` | Builds the `.unitypackage` |
| `*.meta` | Unity's asset ids. They are committed: a package installed from git is read-only, and Unity cannot create them there |

The exporter, file by file:

| File | Role |
| --- | --- |
| `ExportWindow.cs` | The window (Tools > VRChat to s&box > Export Avatar) |
| `BatchExport.cs` | The command line entry point |
| `ExportSettings.cs` | The options, and `ExportReport` |
| `AvatarExporter.cs` | The export itself: runs the steps below in order, installs the s&box files |
| `AvatarPreprocessor.cs` | Copies the avatar, removes optimizers, calls the VRChat build hooks |
| `AnimatorDefaults.cs` | Plays the FX controller to its resting state |
| `AvatarData.cs` | Humanoid bone map, view point, visemes, blink, PhysBones and colliders: writes the `.vrcav` |
| `ModelBuilder.cs` | Rebakes the meshes, builds the skeleton and the sparse blend shapes |
| `DmxWriter.cs`, `VmdlWriter.cs` | Write the `.dmx` and the `.vmdl` |
| `MaterialProps.cs` | Reads a material's properties, locked Poiyomi materials included |
| `MaterialConverter.cs` | Poiyomi, lilToon and generic materials to VRC Toon |
| `TextureExporter.cs` | Copies or bakes textures |
| `Vmat.cs`, `Util.cs` | The `.vmat` writer, coordinates, names, reflection helpers |

Third-party tools are only reached by reflection (`Util.cs`), so the package compiles without the VRChat SDK,
VRCFury or NDMF. Keep it that way: no assembly reference, no copied code. VRCFury's licence forbids bundling it.

## Why the s&box files end with .txt

Unity would try to compile `VrcAvatarRig.cs` as a Unity script and `vrc_toon.shader` as a Unity shader. A folder
named `Sbox~` would hide them from Unity, but a `.unitypackage` cannot carry such a folder. With a `.txt` suffix they
are plain text assets in both kinds of install; `AvatarExporter.InstallProjectFiles` drops the suffix when it copies
them into the s&box project.

When you change the runtime, edit the `.txt` files here (or edit them in an s&box project and copy them back), and
export with "Update the toon shader and avatar code in the project" to push them to the project.

## Testing a change

There is no automated test suite. A change is checked by exporting a real avatar:

1. Reference the package from a VRChat project's `Packages/manifest.json` with a `file:` path, so Unity uses your
   working copy:

   ```json
   "com.frenchcorner.vrchat-to-sbox-avatar-exporter": "file:D:/path/to/vrchat-to-sbox-avatar-exporter"
   ```

2. Export from the command line into an empty s&box project (a folder with a `.sbproj` file is enough to receive
   the files) and read the report:

   ```bash
   Unity.exe -batchmode -projectPath <unity project> -executeMethod VRChatToSbox.BatchExport.Run \
     -avatarScene "Assets/Scene.unity" -avatarObject "Avatar" -avatarOut <s&box project> \
     -avatarReport report.txt -logFile export.log
   ```

3. Compare with an export made before the change. The `.vrcav` and the `.vmat` files are text and can be diffed; the
   `.dmx` contains fresh element ids on every export, so compare the report's counts instead.
4. Open the s&box project in the editor, check that the model and the materials compile, and wear the avatar in play
   mode.

Things that are easy to break:

- **Coordinates.** The `.dmx` is written Z up, facing −Y: `(−x, −z, y) × 39.37`. Points in the `.vrcav` are in the
  compiled model's space, `(z, −x, y) × 39.37`.
- **Morph names.** No underscore: the DMX format reads it as a combination of two morphs.
- **Bone order.** Parents first; the runtime poses the skeleton in one pass.

## Building the .unitypackage

```bash
python Tools~/build_unitypackage.py            # writes VRChatToSboxAvatarExporter-<version>.unitypackage
```

The script packs every file Unity would import (not `Documentation~`, `Tools~` or dot files) under
`Assets/VRChatToSboxAvatarExporter/`, with the ids from the committed `.meta` files, so an asset has the same id in
every kind of install. A file without a `.meta` stops the build: open the package once in Unity (through a `file:`
reference) to have Unity write it.

Unity only imports an archive laid out like its own, and imports nothing, without an error, from one that is not.
What the script takes care of, found by comparing with a package exported by Unity 2022.3:

- GNU tar headers (`ustar  `), not POSIX ones;
- a directory entry for each asset's folder before its files;
- a gzip header written as Unity writes it: a name (`archtemp.tar`) and a real timestamp. A header with the output
  file's name and a zero timestamp was not imported; which of the two mattered was not separated.

Check a build by importing it into a new, empty Unity project: the import must bring the files in, the project must
compile, and the Tools menu must appear.

## Releasing

1. Update `version` in `package.json`, `ExporterVersion` in `Editor/AvatarData.cs` and `CHANGELOG.md`.
2. Run a full export and the `.unitypackage` import check above.
3. Commit, tag `v<version>`, push.
4. Build the `.unitypackage` and attach it to a GitHub release of that tag.
