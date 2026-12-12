# `.anim` animation and skeleton file format

## Scope

This document describes the `.anim` parser and writer in `Shared/GameFiles/Animation/AnimationFile.cs`, including standard animation versions 4–8 and the ION/FruitOfTheDragon version-8 legacy layout.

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

- `Unknown0_alwaysOne`: an integer read after the version. It is not always 1; some existing files use 0 or 2.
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

### ION/FruitOfTheDragon version-8 layout

ION files insert a 32-byte block before the bone count:

- Offset 39: 28 zero bytes.
- Offset 67: float `0.8333333`, normally `5 / 6`.
- Offset 71: bone count.
- Offset 75: first bone record.

For the validated Terminator Calgar animation:

- Version: 8
- Header word at offset 4: 2
- Frame rate: 30
- Skeleton name: `terminator_calgar`
- Flag count: 0
- Bone count: 176
- First bone: `skl_m_animroot`, parent `-1`
- The ION block is preserved for byte-exact saving.

The ION layout is detected from:

- Version 8
- Header position 39
- 28 zero bytes at offsets 39–66
- Float near `5 / 6` at offset 67
- A plausible bone count at offset 71
- Valid bone-name records beginning at offset 75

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

### ION legacy version 8

ION uses the same integer mapping-table concept, but it is in the alternate version-8 body:

- Translation mappings: `176 × int32`
- Rotation mappings: `176 × int32`

For the sample animation:

- 26 static translation mappings
- 17 dynamic translation mappings
- 23 static rotation mappings
- 80 dynamic rotation mappings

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

### ION legacy version-8 frame layout

After the ION translation and rotation mapping tables:

```text
staticTranslationCount: uint32
staticRotationCount: uint32
staticFrame:
    staticTranslationCount × 3 float32
    staticRotationCount × 4 int16

dynamicTranslationCount: int32
dynamicRotationCount: int32
frameCount: int32

for each frame:
    dynamicTranslationCount × 3 float32
    dynamicRotationCount × 4 int16
```

Exact layout for the Terminator Calgar sample:

| Offset | Size | Field |
|---:|---:|---|
| 4213 | 704 | 176 translation mappings |
| 4917 | 704 | 176 rotation mappings |
| 5621 | 4 | static translation count: 26 |
| 5625 | 4 | static quaternion count: 23 |
| 5629 | 312 | static translations: 26 × 12 bytes |
| 5941 | 184 | static quaternions: 23 × 8 bytes |
| 6125 | 4 | dynamic translation count: 17 |
| 6129 | 4 | dynamic quaternion count: 80 |
| 6133 | 4 | frame count: 26 |
| 6137 | 21944 | 26 frames × 844 bytes |

Each dynamic frame has:

- 17 translations × 12 bytes = 204 bytes
- 80 quaternions × 8 bytes = 640 bytes
- Total frame size = 844 bytes

The file is 28081 bytes and has no trailing unread bytes.

## Ghazghkull ION legacy variant

Ghazghkull files use the ION legacy version-8 layout but add a second skeleton/bind-pose prefix and may contain 136 bones.

The skeleton file:

```text
animations\skeletons\ghazghkull_base.anim
```

contains:

- 136 bones
- no static-frame block
- 136 dynamic translation tracks
- 136 dynamic rotation tracks
- one frame containing the bind pose

Attack and animation clips use the same 136-bone table and mapping layout. The forward attack sample contains:

- 24 static translations
- 17 dynamic translations
- 54 static rotations
- 76 dynamic rotations
- 107 dynamic frames

This layout is also byte-exact on re-save. Other Ghazghkull animation files in the `ghazghkull_base` folders contain 136-bone variants with different frame counts and the same mapping/static/dynamic structure.

## Saving behavior

`AnimationFile.Create()`:

1. Reads the common header.
2. Detects the ION legacy layout before normal version-8 parsing.
3. Reads and validates the bone table.
4. Reads the version-specific part/frame data.
5. Throws if bytes remain unread.

`AnimationFile.ConvertToBytes()`:

1. Writes the header and body.
2. Reloads the generated bytes with `AnimationFile.Create()`.
3. Throws if reloading fails or leaves bytes unread.

The ION legacy layout preserves:

- The 28-byte post-header block.
- The ION unknown float.
- The complete bone table and parent IDs.
- Translation and rotation mappings.
- Static frame counts and data.
- Dynamic frame counts and data.

Standard version-8 saving continues to use `AnimationFileV8Writer`, while ION legacy version-8 writing uses the integer-mapping/frame layout above.

## Validation sample

The following ION animation loaded and re-saved byte-exactly:

```text
anim.pack
animations\characters\terminator_calgar\shoot_stand\terminator_calgar_dual_gauntlets_shoot_stand_to_shoot_aim_01.anim
```

Validated values:

- Version: 8
- Bone count: 176
- One animation part
- Static frame: present
- Dynamic frame count: 26
- Original size: 28081 bytes
- Re-saved size: 28081 bytes
