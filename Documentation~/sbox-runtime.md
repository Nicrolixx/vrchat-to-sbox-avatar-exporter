# The s&box runtime

The exporter installs six C# files and a shader in the s&box project. This page explains what they do, how to use
them from your game, how a frame goes and what the rig relies on. The runtime was run in a VR fork of s&box's Sandbox
game mode, on s&box 26.12.08a, on a flat screen, with one avatar and one player; it has not been tried in a
headset or with a second player yet.

## The files

| File in the s&box project | What it is |
| --- | --- |
| `Code/Avatar/VrcAvatarDefinition.cs` | `VrcAvatarDefinition`, the `.vrcav` game resource, with `VrcPhysBoneDefinition` and `VrcPhysBoneColliderDefinition` |
| `Code/Avatar/VrcAvatarBody.cs` | `VrcAvatarBody`: what a rig wears, whichever way the avatar came (a skeleton, a description, one or more models), and `VrcAvatarInfo`, the description |
| `Code/Avatar/VrcAvatarRig.cs` | `VrcAvatarRig`: one worn avatar |
| `Code/Avatar/VrcPhysBoneChain.cs` | `VrcPhysBoneChain`: one PhysBone, simulated |
| `Code/Avatar/VrcAvatarBundle.cs` | `VrcAvatarBundle`: reads and checks an avatar [bundle](bundle-format.md) |
| `Code/Avatar/VrcAvatarBuilder.cs` | `VrcAvatarBuilder`: makes a bundle's textures, materials and models in memory |
| `Assets/shaders/avatar/vrc_toon.shader` | The toon surface shader every exported material uses |

They have no dependency on a particular game. In the package they are kept in `Sbox/`, each with a `.txt` suffix so
that Unity does not try to compile them; the suffix is dropped when they are installed.

## What your game must provide

- **A body on the engine's human skeleton**: a `SkinnedModelRenderer` whose model has the bones of
  `models/citizen_human/human.vmdl` (`pelvis`, `spine_0`, `arm_upper_L`, `hand_R`, `finger_index_0_L`, ...). The rig
  was only run on that model.
- **That body animated as usual.** Walking, crouching, IK, finger poses: whatever your game does to the body, the
  avatar follows, because it copies the body's pose bone by bone.
- **A call every frame**, after the engine has finished animating (see [How a frame goes](#how-a-frame-goes)).

## The API

```csharp
public sealed class VrcAvatarBody
{
    public string Key { get; }                        // tells two avatars apart: a compiled avatar's file path
    public VrcAvatarInfo Info { get; }                // bone map, visemes, PhysBones...
    public bool IsValid { get; }

    public static VrcAvatarBody From( VrcAvatarDefinition definition );   // a compiled avatar
    public void Release();                            // frees the textures of an avatar built in memory
}

public sealed class VrcAvatarRig
{
    public readonly VrcAvatarBody Avatar;             // the avatar
    public readonly VrcAvatarInfo Definition;         // its description
    public readonly SkinnedModelRenderer Body;        // the body it is worn on
    public readonly SceneModel[] SceneModels;         // the avatar's own scene objects, one per model
    public bool IsValid { get; }                      // false once the body or a scene object is gone

    public VrcAvatarRig( VrcAvatarBody avatar, SkinnedModelRenderer body );
    public void Update( bool hideHead, bool viewer, bool physBones );
    public void Destroy();
}
```

| Member | Meaning |
| --- | --- |
| Constructor | Builds the bone map, the rest pose offsets, the scale, the PhysBone chains and the morph indices. It can throw when the avatar's model cannot be used: catch the exception and keep the default body |
| `Update( hideHead, ... )` | `hideHead`: collapse the head and everything under it to a point. Pass true for the local player in first person or in VR, so they do not see the inside of their own head |
| `Update( ..., viewer, ... )` | Whether the body is currently hidden from its owner. s&box's `PlayerController` tags the body object `viewer` in first person; pass `body.GameObject.Tags.Has( "viewer" )` and the avatar is hidden the same way |
| `Update( ..., physBones )` | Simulate PhysBones this frame. Off leaves hair, tails and clothes stiff, and brought the cost of the test avatar down to about a third |
| `Destroy()` | Deletes the avatar's scene objects and shows the body again |
| `VrcAvatarBody.From( definition )` | Wraps a compiled avatar: one model, whose bones are the skeleton. Make it once per avatar and share it between the players who wear it |

**Changed since 0.1.0:** the rig's constructor took a `VrcAvatarDefinition`; it now takes a `VrcAvatarBody`, so that
the same rig wears a compiled avatar and one built in memory from a bundle. Replace `new VrcAvatarRig( definition,
body )` with `new VrcAvatarRig( VrcAvatarBody.From( definition ), body )`. `SceneModel` became `SceneModels`.

`Update` hides the body (and the clothes bone-merged onto it) by turning off their rendering; the body is still
animated and still carries what the player holds.

## A complete system

One rig per player, the choice synced to everyone, and the rigs updated at the right moment. This is the system
that game uses, shortened and with the game-specific parts taken out. The version below compiles on s&box 26.12.08a
but was not run as written, so treat it as a model to adapt.

```csharp
/// On the player's object: the avatar this player wears, known to every client.
public sealed class AvatarWearer : Component
{
    [Property] public SkinnedModelRenderer Body { get; set; }

    /// The path of the .vrcav file, empty for the default body. Set by the owner.
    [Sync] public string AvatarPath { get; set; }

    /// True for the player who should not see their own head (first person, VR).
    public bool HideOwnHead { get; set; }
}

public sealed class AvatarSystem : GameObjectSystem<AvatarSystem>
{
    readonly Dictionary<AvatarWearer, VrcAvatarRig> _rigs = new();
    readonly HashSet<string> _missing = new();

    public AvatarSystem( Scene scene ) : base( scene )
    {
        // The engine animates at Stage.UpdateBones and again at Stage.FinishUpdate, order 0. Go after both.
        Listen( Stage.FinishUpdate, 50, UpdateAvatars, "Avatars" );
    }

    void UpdateAvatars()
    {
        if ( Scene.IsEditor ) return;

        foreach ( var (wearer, rig) in _rigs.ToArray() )
        {
            if ( wearer.IsValid() && rig.IsValid ) continue;
            rig.Destroy();
            _rigs.Remove( wearer );
        }

        foreach ( var wearer in Scene.GetAllComponents<AvatarWearer>() )
        {
            var path = wearer.AvatarPath ?? "";
            _rigs.TryGetValue( wearer, out var rig );

            // The player changed avatar, or the game gave them another body
            if ( rig is not null && (rig.Avatar.Key != path || rig.Body != wearer.Body) )
            {
                rig.Destroy();
                _rigs.Remove( wearer );
                rig = null;
            }

            if ( rig is null && path.Length > 0 && wearer.Body.IsValid() && !_missing.Contains( path ) )
            {
                // An avatar this client does not have: keep the default body, and ask only once
                if ( !ResourceLibrary.TryGet<VrcAvatarDefinition>( path, out var definition ) || !definition.Model.IsValid() || definition.Model.IsError )
                {
                    _missing.Add( path );
                    continue;
                }

                try { rig = _rigs[wearer] = new VrcAvatarRig( VrcAvatarBody.From( definition ), wearer.Body ); }
                catch ( Exception e ) { Log.Warning( e, $"Avatar '{path}' could not be worn" ); _missing.Add( path ); }
            }

            rig?.Update( !wearer.IsProxy && wearer.HideOwnHead, wearer.Body.GameObject.Tags.Has( "viewer" ), true );
        }
    }
}
```

Things the real system also does, which you will want:

- **Let the player choose.** The original keeps the choice in a saved console variable and exposes a console command that
  lists `ResourceLibrary.GetAll<VrcAvatarDefinition>()` and accepts a file path, a folder name or the avatar's
  display name. The owner copies the choice into the synced property.
- **Guard `Update` with a try/catch** per player, so that one broken avatar does not stop the others.
- **A switch for PhysBones**, for slow machines and crowded servers.

Remember that a compiled avatar another player wears can only be shown if this client has its files: such avatars
have to be part of the published game. The other way is a [bundle](bundle-format.md): one file the game downloads
from wherever you host it and builds in memory with `VrcAvatarBundle.Read` and `VrcAvatarBuilder.BuildAsync`
(see the example at the end of that page, and [Avatar servers](avatar-server.md)).

## How a frame goes

1. Your game animates and poses the player's body as it always does.
2. At `Stage.FinishUpdate`, each humanoid bone of the avatar takes the world rotation of the body's bone of the same
   role, through an offset computed once from both rest poses. Limb bones are matched by the direction they point
   in, so an avatar made in a T pose lies correctly on a body made in an A pose.
3. The hips are moved so that the avatar's view point sits on the body's eyes.
4. Each arm is bent with a two-bone IK so that the hand lands exactly on the body's hand: held tools stay in the
   avatar's hands whatever the avatar's arm length.
5. PhysBone chains are stepped from their roots, in world space, when the avatar is within 1,500 units of the
   camera.
6. With `hideHead`, the head and everything under it is scaled to a point.
7. Every bone is written with `SceneModel.SetBoneWorldTransform`, the bounds are set from the bones, and the face is
   updated: a blink every few seconds, and the viseme morphs from `Voice.Visemes`.

The bone map, from Unity's humanoid names to the engine's skeleton:

| Unity | Engine |
| --- | --- |
| Hips, Spine | `pelvis`, `spine_0` |
| Chest, UpperChest | `spine_1`, `spine_2` (an avatar without an UpperChest puts its Chest on `spine_2`) |
| Neck, Head | `neck_0`, `head` |
| Shoulder, UpperArm, LowerArm, Hand | `clavicle`, `arm_upper`, `arm_lower`, `hand` |
| UpperLeg, LowerLeg, Foot, Toes | `leg_upper`, `leg_lower`, `ankle`, `ball` |
| Thumb, Index, Middle, Ring, Little (Proximal, Intermediate, Distal) | `finger_thumb`, `finger_index`, `finger_middle`, `finger_ring`, `finger_pinky`, with `_0`, `_1`, `_2` |

Sides are `Left` and `Right` in Unity, `_L` and `_R` in the engine.

## What the rig relies on

- **The avatar is a standalone `SceneModel`, not a `SkinnedModelRenderer` component.** The engine animates a
  renderer component every frame (to its rest pose, for a model without an animation graph), so a pose written into
  one only holds if it is written last. Nothing else writes a scene model of your own, and it is how the engine
  itself poses its first person copies of a body.
- **`Model.Bones.AllBones[i].LocalTransform` is the bone's rest transform in model space**, not in its parent's
  space, on s&box 26.12.08a. The rig derives the parent-space transforms itself.
- **Bones come parents first** in the model, which the single-pass pose and the PhysBone builder count on. The
  exporter writes them that way.
- **The avatar is scaled so that its view point is at the body's eye height.** The player keeps their own height;
  a small avatar is enlarged and a tall one reduced.
- **Lip sync is driven by the rig.** The `.vmdl` also declares the engine's `viseme_*` morph frames, but on
  26.12.08a `Model.Morphs.GetVisemeMorph` returns 0 for them.
- **A mesh on the engine's error material is not skinned.** If part of the avatar stays in its rest pose while the
  rest follows the body, look at its material first, see [Troubleshooting](troubleshooting.md).

## Performance

Measured in the s&box editor with the test avatar (499 bones, 101 PhysBones, 180,216 vertices): 0.2 ms per frame
for one avatar, 0.07 ms with PhysBones off.

## Not done yet

- A ragdoll made from the avatar, and the avatar in a first person shadow: both still use the default body.
- Leg IK on the avatar: with proportions far from the body's, the feet float or sink slightly.
- PhysBone grabbing and posing, eye look blend shapes.
