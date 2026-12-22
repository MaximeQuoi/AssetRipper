Unofficial fork of [AssetRipper](https://github.com/AssetRipper/AssetRipper) 2.0.0 with **UnityCN (Unity China / Tuanjie)** and **NetEase** encrypted bundle support.

## What's new

- Decryption of UnityCN encrypted asset bundles (`0x400` flag, or `0x200` before 2020.3.34 / 2021.3.2 / 2022.1.1).
- **Keys of 24 and 32 characters**: raw 24 characters (AES-192), Base64 (24 characters), 32 hexadecimal characters (AES-128), raw 32 characters (AES-256), as well as raw 16 characters and 48/64 hexadecimal characters. Ambiguous keys are resolved by checking the decrypted bundle signature.
- **Automatic key discovery from Il2CppDumper output**: select `dump.cs` or `stringliteral.json` in *Settings → UnityCN key file*. Every possible key is tried on the encrypted bundles, including **every 32 digit hex key found anywhere in the file** (comments, `0x...` values, longer strings, GUIDs), and the right one(s) are kept, even when a game uses several keys. The keys found are logged and listed on the settings page.
- **Known keys** from [AnimeStudio](https://github.com/Escartem/AnimeStudio) are tried automatically (Punishing Gray Raven, Neural Cloud, Archeland, Higan: Eruthyll...).
- Same decryption as AnimeStudio: `#$manjuuunity*!@` signature and `0x1000` flag supported; for Unity versions up to 2022, the ambiguous `0x200` flag is read both ways and the consistent reading is kept.
- **NetEase protected bundles** (Yidun, `libnesec.so`): the encrypted first block is detected and decrypted automatically, no key needed.
- The open file limit is raised at startup on Linux and macOS, so large games (thousands of bundles) no longer fail with "Too many open files".
- Several manual keys can be given, separated by `;`.
- Environment variables: `ASSETRIPPER_UNITYCN_KEY`, `ASSETRIPPER_UNITYCN_KEYFILE`.

## Shaders of older Android games (new in 2.0.0-unitycn.11)

- The OpenGL ES shader translation now also works for games built with **Unity 2018 and older** (OpenGL ES 2 programs, as in Hoopa City 2). Their shaders were exported as plain white placeholders; they are now translated from the game's own code, so vertex-colored models, particles and UI keep their look in the editor.
- To open an Android game made of an APK and an OBB, use *File → Open Files* and select **both files** (not *Open Folder*).

## Cut folder names restored (new in 2.0.0-unitycn.10)

- Some games cut each folder part of their bundle names to its last characters (`ota+texture@_alliance_fleet` for the folder `ui_alliance_fleet`). In direct export, such a cut name is replaced by the full folder name when exactly one folder in the container paths of the loaded bundles ends with it (`ary_celebration` becomes `ui_anniversary_celebration`). Names with no match, or several, are kept as they are.

## Folders for bundled assets (new in 2.0.0-unitycn.9)

- With *Bundled assets export mode: Direct export*, assets whose bundle gives no project path no longer land at the root of `Assets`:
  - container keys that are bare addresses (`ui_shop` instead of `Assets/.../ui_shop.prefab`) go to folders built from the bundle name, with `@` as a separator and the part before `+` dropped: `ota+texture@alliance_fleet@sp_bg_guild` gives `Assets/AssetBundles/texture/alliance_fleet/...`, `ui_shop` gives `Assets/AssetBundles/ui/ui_shop.prefab`;
  - assets missing from the container (materials, atlas textures, meshes...) go next to the assets the bundle lists, in a folder per class, instead of `Material/`, `Texture2D/` or `Sprite/` at the root.

## No more "Too many open files" on Linux and macOS (new in 2.0.0-unitycn.8)

- Game files are read through a **pool of at most 128 file handles**: a file is reopened on demand instead of staying open until the end of the export. The data of an uncompressed bundle used to keep its file open, one handle per bundle, which exceeded the Linux limit with large games (the full test game, 14,000 bundles, now loads with a hard limit of 512 open files).
- Managed assemblies are read into memory instead of staying open.
- The open file limit is raised to the system maximum (`/proc/sys/fs/nr_open` on Linux, raising the hard limit too when allowed; `kern.maxfilesperproc` on macOS), and the result is logged.

## Animations in the direct export (new in 2.0.0-unitycn.7)

- **Animation clips in GLB files**: the clips of a model's Animator controller (override controllers included) or legacy Animation component are written as glTF animations, sampled from the Unity curves (position, rotation, euler, scale). A character's GLB plays its clips in Blender, three.js or any glTF viewer.
- **Imported animation files** (`model@take`) whose bones were stripped: the skeleton is rebuilt from the Avatar, in its pose, so the take plays on it. When a file holds the clips of several models, each model gets the clip that fits its skeleton.
- Humanoid (muscle) clips are not converted yet.

## Models in the direct export (new in 2.0.0-unitycn.6)

- **Skinned meshes in GLB files**: the primary content (direct) export now writes the meshes of `SkinnedMeshRenderer`s with their skeleton (joints and inverse bind matrices from the bind poses). Characters and animated models no longer come out invisible, as a bare bone hierarchy. When the skeleton cannot be used, the mesh is still exported in its bind pose.
- Node names are made unique in each model, as glTF skins require.
- `_BumpMap` / `_NormalMap` are exported as normal maps, `_BaseMap` / `_Albedo` as base color.

## Unity projects of IL2CPP games (new in 2.0.0-unitycn.5)

- **DumpCsToAssemblies** (in the archives, folder `DumpCsToAssemblies`): rebuilds compilable stub assemblies from Il2CppDumper's `dump.cs` when `global-metadata.dat` cannot be read (encrypted). Put them in the game's `Managed` folder: the exported project compiles, MonoBehaviours keep their fields and scripts, with empty method bodies that never throw.
  `DumpCsToAssemblies <dump.cs> <Unity editor Contents (macOS) or Editor/Data folder> <output> [--sources] [--real <folder>]`.
  Extension methods, default values, auto-properties and singletons (`Instance`) are kept; `--real` replaces the stubs of packages by their real assemblies (UnityEngine.UI, Timeline...).
- **Shaders translated from OpenGL ES**: the GLES3 programs of a shader are translated to HLSL, so the exported shaders render instead of being replaced by dummies; shaders that cannot be translated keep their render states (blending, depth, culling, stencil) in the dummy.
- **Deterministic GUIDs**: an exported asset gets the same GUID in every export (derived from its file and path ID), so a large game can be exported in parts and merged into one project.
- TextAssets with a non-Unity extension (`.skel`, `.atlas`) are exported with a usable one, so Spine data keeps working.
- The stubs of UI components that draw no mesh no longer render white rectangles.

## Downloads

| Platform | File |
|---|---|
| Windows x64 / ARM64 | `AssetRipper_UnityCN_win_x64.zip` / `AssetRipper_UnityCN_win_arm64.zip` |
| Linux x64 / ARM64 | `AssetRipper_UnityCN_linux_x64.tar.xz` / `AssetRipper_UnityCN_linux_arm64.tar.xz` |
| macOS Intel / Apple Silicon | `AssetRipper_UnityCN_mac_x64.tar.xz` / `AssetRipper_UnityCN_mac_arm64.tar.xz` |

`SHA256SUMS.txt` lists the checksums. On macOS, the binaries are not signed: run `xattr -dr com.apple.quarantine <folder>` after extracting if Gatekeeper blocks them.

This build is not affiliated with the AssetRipper project.
