# `.anim` animation and skeleton file format

## Scope

This document describes the `.anim` parser and writer in `Shared/GameFiles/Animation/AnimationFile.cs`, including animation versions 4–8 and the ION/FruitOfTheDragon version 8 layout.

An `.anim` can represent:

- a skeleton, usually containing one pose/static or bind-frame part;
- an animation clip, containing dynamic and/or static bone tracks;
- a v8 multi-part animation, with per-part mappings and channel packing.

The parser does not treat skeleton and animation files differently. The distinction comes from their bone table, mappings, static frame, and dynamic frames.

## Common header

The header begins at offset 0.

| Offset | Size | Field |
|---:|---:|---|
| 0 | 4 | `uint32` animation version |
| 4 | 4 | unknown/header word |
| 8 | 4 | `float32` frame rate |
| 12 | 2 | skeleton-name byte length |
| 14 | variable | skeleton name |
| after name | 4 | flag count for versions greater than 6 |
| after flags | variable | CA string flags |
| after flags | 4 | `float32` total animation play time |

Versions 4–6 do not have the flag section. Versions 7 and 8 do.

Supported versions are 4, 5, 6, 7, and 8. Other versions throw `Unsupported animation format`.

### Header fields

- `Subversion`: an integer read after the version. It is not always 1; files use 0, 1 or 2. It does not select a body layout.
- `SkeletonName`: the animation/skeleton name, stored with a 16-bit byte length.
- `FlagVariables`: names/flags for versions 7 and 8.
- `AnimationTotalPlayTimeInSec`: duration in seconds.

## Bone table

After the common header, every supported `.anim` layout has a bone count followed by bone records.

### Standard layouts

```text
uint32 boneCount
for each bone:
    int16 nameLength
    byte[nameLength] name
    int32 parentBoneId
```

Bone IDs are assigned by record position. `ParentId == -1` means no parent.

### ION/FruitOfTheDragon version 8

ION writes version 8 too, but it is a different format from the packed Warhammer 3 version 8. `Subversion` does not tell them apart: ION has version 8 with subversion 1 (755 files) and 2 (3,584 files), and WH3 has version 8 with subversion 0, 1 and 2.

The standard header is followed by an extension block before the bone count. In every ION version-8 file the standard flag count and play time are 0; the real play time is in the extension.

```text
byte[24]   reserved, always zero
uint32     count
count x    string (uint16 length + chars)   names of other skeletons this animation is compatible with
float32    play time in seconds             == (frameCount - 1) / frameRate
```

`IonHeaderExtension.IsPresent` is the only test: version 8 and the 24 bytes after the standard header are zero. WH3 version 8 has the bone count there, and even with zero bones the next word is the non-zero unknown value (6), so the two cannot be confused.

After the extension, ION version 8 continues with the normal bone table and then the version 7 body (see below), not the packed version 8 body.

## Mapping records

### Standard versions 4–7

After the bones, an animation part stores one translation mapping and one rotation mapping for each bone:

```text
int32[boneCount] translationMappings
int32[boneCount] rotationMappings
```

Mapping values are:

| Value | Meaning |
|---:|---|
| `-1` | no track |
| `0–9999` | dynamic track ID |
| `10000 + N` | static track ID `N` |

### ION version 8

Version 7 body, unchanged: int32 mapping tables, static frame, dynamic frames. There is no `unknown value (6)` and no part count; an ION version 8 file has exactly one part.

## Frames

### Standard versions 4–6

After the mapping tables:

```text
dynamicTranslationCount: int32
dynamicRotationCount: int32
frameCount: int32
```

If both track counts are zero, the file stores only `frameCount` and no frame data.

Otherwise, each frame is:

```text
for dynamicTranslationCount:
    float32 X
    float32 Y
    float32 Z

for dynamicRotationCount:
    int16 W
    int16 X
    int16 Y
    int16 Z
```

Quaternions are decoded as `int16 / 32767`.

### Version 7 static frame

Version 7 adds a static-frame block before dynamic tracks:

```text
staticTranslationCount: uint32
staticRotationCount: uint32
staticFrameTranslations[staticTranslationCount]: float32 XYZ
staticFrameQuaternions[staticRotationCount]: int16 XYZW
```

The static frame is often a bind pose or hand-pose data.

### Standard version 8

Standard v8 has a multi-part body. It begins with:

- A second `uint32` value, normally 6.
- `uint32` animation-part count.

For each part:

1. Signed-byte translation optimization rate for every bone.
2. Signed-byte rotation optimization rate for every bone.
3. Translation range-table length.
4. Quaternion range-table length.
5. Range entries.
6. Static translation count.
7. Static quaternion count.
8. Optional static frame.
9. Dynamic translation count.
10. Dynamic quaternion count.
11. Dynamic frame count.
12. Dynamic frames.

The optimization rates encode packing and static/dynamic mapping:

| Translation rate | Encoding |
|---:|---|
| 12 | dynamic raw float32 XYZ |
| 3 | dynamic ranged 3 × sbyte |
| -12 | static raw float32 XYZ |
| -3 | static ranged 3 × sbyte |
| 0 | no track |

| Rotation rate | Encoding |
|---:|---|
| 8 | dynamic raw int16 XYZW |
| 4 | dynamic ranged 4 × sbyte |
| -8 | static raw int16 XYZW |
| -4 | static ranged 4 × sbyte |
| 0 | no track |

Ranged values use a center and width range table:

```text
float32 value = center + signedByte / 127 * halfWidth
```

### ION version 8 frame layout

Same as version 7:

```text
staticTranslationCount: uint32
staticRotationCount: uint32
staticFrame:
    staticTranslationCount x 3 float32
    staticRotationCount x 4 int16 (/ 32767)

dynamicTranslationCount: int32
dynamicRotationCount: int32
frameCount: int32

for each frame:
    dynamicTranslationCount x 3 float32
    dynamicRotationCount x 4 int16 (/ 32767)
```

A part with no dynamic tracks stores only the frame count (`DeclaredFrameCount`).

## Saving behavior

`AnimationFile.Create()`:

1. Reads the common header, and the ION extension if version 8 and the zero block is present.
2. Reads the bone table.
3. Reads the packed version 8 body, or the version 7 style body for versions 4 to 7 and ION version 8.
4. Throws if bytes remain unread.

`AnimationFile.ConvertToBytes()` writes the same structure and reloads the result to validate it. `AnimationFileV8Writer` is used only for the packed version 8 body.

## How the layout was found

Method, repeatable with `dotnet run --project Tools/AnimationSurvey -- --export --load-check`:

1. Export every `.anim` from the ION and WH3 packs.
2. Load each file with the unmodified loader. Versions 4 to 7 (both games) and WH3 version 8 loaded and re-saved byte-exact; every ION version 8 file (4,339) failed with bytes left over, subversion 1 as well as 2.
3. Hex dump the smallest ION version 8 files. The body after the bone table was a version 7 body, and between the header and the bone count were 24 zero bytes, a count and strings, and a float.
4. Summarise the block over all ION version 8 files: the 24 bytes are always zero, the count is 0, 1, 2 or 4, and the float matches `(frames - 1) / frameRate` in every file.
5. Make the loader read the block and use the version 7 body. Result: 46,326 of 46,326 non-empty files (ION 5,703 and WH3 40,623) load to the last byte and re-save byte-identical, with unit-length quaternions, valid parent and mapping ids, and a matching play time. The 16 other files are empty.

The same check is `NewGameDiskLoadingTests.IonAnimations_AllLoadToTheLastByteAndRoundTrip` (set `ION_DATA`).

Unknown: what the 24 reserved bytes are for (zero in all 4,339 files), and why the standard play time is 0 when the extension has it.