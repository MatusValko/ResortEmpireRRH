# NPC appearance generator

Guests and workers get a random but reproducible look when they spawn.

| NPC kind | Varies | Fixed |
|---|---|---|
| Worker (`Assets/Prefabs/Staff/Worker.prefab`) | hair shape, hair colour | body, uniform (white shirt, tie) |
| Guest (`Assets/Prefabs/Staff/Customer.prefab`) | hair shape, hair colour, T-shirt colour, trousers/shorts + their colour | body |

## Where things are

- Scripts: `Assets/Scripts/Appearance/` (runtime, `ResortEmpire.Appearance` namespace, `ResortEmpire.Runtime` assembly).
- Config: `Assets/Data/Appearance/`
  - `GuestAppearance.asset`, `WorkerAppearance.asset` — one profile per NPC kind.
  - `HairShapes.asset` (prefabs), `HairColors.asset`, `ShirtColors.asset`, `PantsColors.asset` (colours), `GuestLegwear.asset` (body meshes: shorts / trousers).
- Hair prefabs: `Assets/Prefabs/Appearance/Hair/`; meshes: `Assets/3dModels/Humans/Appearance/`.
- Editor: `Assets/Editor/Appearance/` (Inspector probability tables, asset generator).
- Tests: `Assets/Tests/EditMode/NpcAppearanceTests.cs`.

The `NpcAppearance` component on the prefab roots generates the look in `Awake`, i.e. right when
`CustomerArrivalBehaviour` / `WorkersManagers` instantiate the prefab. No spawn code was changed.

## Categories and probabilities

Every pool (section) has its own list of **categories** — name + weight, any number of them — and every
item has a stable `Id`, a `Category` (dropdown of the pool's categories) and a payload.

- Weights are relative numbers and are normalised, so 8 / 1.8 / 0.2 means the same as 80 / 18 / 2.
  A new pool starts with Common 60 / Rare 30 / Exotic 10.
- A category weight is split evenly among its items: `P(item) = share(category) / items in category`.
  Example: hair colours Common 80 % with 3 items gives 26.67 % per item.
- **Empty category rule:** if a category has no items, its weight is redistributed over the non-empty
  categories proportionally to their weights (60 / 30 / 10 with no Exotic items becomes 66.7 / 33.3 / 0).
  The Inspector shows a warning. If all used categories have weight 0, every item is equally likely.
  An item whose category was deleted never appears (warning in the Inspector).
- Add a category with `+` under `Categories`; renaming one is safe (items refer to a hidden stable id).
- The pool Inspector shows every category's total % and % per item, then "item -> %". The profile
  Inspector shows the same tables per slot (fold-outs under "Resulting probabilities") and warnings.

## Current tables (owner's numbers)

| Pool | Category (weight) | Items |
|---|---|---|
| HairColors | Common 80 | black, dark_brown, brown |
| | Rare 18 | blonde, ginger |
| | Exotic 2 | grey, platinum, blue, pink, green, purple |
| ShirtColors | Common 60 | white, black |
| | Rare 30 | sky, red, yellow, green, orange |
| | Exotic 10 | purple, pink, teal, gold, neon_lime, neon_pink |
| PantsColors | Common 80 | navy, khaki, black, grey, brown, light_blue |
| | Rare 18 | white, olive, forest |
| | Exotic 2 | burgundy, purple, neon_pink, red |
| GuestLegwear | Common 100 | shorts, trousers |
| HairShapes | Common 60 / Rare 30 / Exotic 10 | classic, short, buzz / long, bun, ponytail, bald / spiky, mohawk, afro |

`NpcAppearanceConfigTests` checks these group totals. `NpcAppearanceAssetGenerator.ApplyCategoryConfig()`
puts existing pools on these tables (values kept); new projects get them from the generator.

## How to add an item

1. Open the pool in `Assets/Data/Appearance/` (e.g. `ShirtColors`).
2. Add an element to `Items`: enter a new unique `Id` (lower_case, never reuse or rename a shipped id),
   pick its `Category`, set the value (colour / prefab / mesh). An empty prefab is valid (e.g. `bald`).
3. Check the percentages below the list.

New hair or hat prefab: the prefab root is placed at the head bone (`spine.006`) with local position 0,
rotation 0 and scale 1, so model it in head-bone space (+Y up, +Z towards the face). Use the human
material (`Idle (3).fbx` -> `Material`) with UVs in the white palette cell (bottom-left quarter of
`Texture.png`, i.e. u and v in 0..0.25), then the hair colour tint shows correctly.

New trait type (e.g. hats): add a slot to the profile with a new id; for a new kind of visual change add
a value to `AppearanceSlotTarget` and handle it in `NpcAppearance.ApplyVisuals`.

## Seeds

- Every NPC has one integer seed. Same profile + same seed = same look. Each slot uses its own random
  stream derived from (seed, slot id), so adding a slot later does not change the existing traits.
- Profile `Seed Mode`:
  - `Random Each Run` — a new master seed every Play session (logged in the Console, copy it into
    `Master Seed` to reproduce that run).
  - `Fixed Master Seed` — the n-th guest (or worker) of every run gets the same seed, so a whole run's
    NPC sequence is reproducible as long as the spawn order is the same.
- Per NPC: `NpcAppearance` -> `Use Fixed Seed` + `Fixed Seed` gives that instance a fixed look.
- Code: `npc.Generate(seed)`, `AppearanceGenerator.Generate(profile, seed)` or, for batches,
  `AppearanceGenerator.Generate(profile, ref random)` with an `AppearanceRandom`.
- The PRNG is `AppearanceRandom` (SplitMix64, fixed algorithm), not `UnityEngine.Random`, so it does not
  disturb other random game logic and gives the same result on every platform.
- Profile `Enabled` turns generation off for that kind (the original model look stays).

## Colours and meshes

- Colours are applied with `MaterialPropertyBlock` (`_BaseColor`) on the model's own material; no
  material is duplicated per NPC.
- The original `Body` mesh has one material and one palette texture, so the guest body variants
  (`GuestBody_Shorts`, `GuestBody_Trousers`) are copies of the body mesh with 3 sub-meshes:
  0 = unchanged parts (skin, shoes, belt), 1 = T-shirt, 2 = trousers. Tinted parts use UVs in the white
  palette cell. The tie becomes part of the T-shirt and the sleeves end at the elbow. The FBX itself is
  not modified. Workers keep the original body mesh.
- The model's own hair (`Hiar`) is hidden when a profile has a Hair slot; `classic` is the original
  hair shape baked into a hair prefab.
- Hair shapes `buzz`, `long`, `bun`, `ponytail`, `spiky`, `mohawk` use a "fitted" cap: its hairline
  follows the model's own hair (temples, behind the ears, nape) and every shell point lies outside all
  head vertices within a 12° cone, so the boxy head corners cannot poke through. `long` also covers the
  ears and has a closed curtain (outer/inner wall, hem, end faces). `classic`, `short`, `afro` are kept
  as they were. Hair is rigid on the head bone, so running (head tilt ~19°) does not open gaps;
  `NpcAppearanceConfigTests` checks the skull coverage against the model's own hair.
- `NpcAppearanceAssetGenerator.GenerateAll()` (no menu item on purpose) rebuilds the hair meshes,
  hair prefabs and body meshes in place; pools and profiles are only created when missing, so hand
  edits are never overwritten.

## Saving (prepared, no save system yet)

An appearance is stored as a small `AppearanceData` record (JSON via `JsonUtility`, shortened):

```json
{"npcKind":"Guest","generatorVersion":1,"seed":1460191994,
 "traits":[{"slot":"hair_shape","id":"afro"},{"slot":"shirt_color","id":"pink","hasColor":true,"color":{...}}]}
```

- It stores the seed **and** the chosen ids (+ colour values). Ids, not list indices, so adding,
  removing or reordering pool items later does not change old saves.
- `NpcAppearance` implements `IAppearanceSaveable`: `Capture()` returns the record, `Apply(data)`
  restores it. `AppearanceSaveUtility.ToJson / FromJson / CaptureAll` are helpers for a future
  `SaveService`, which writes JSON to `Application.persistentDataPath` (never into `Assets/`).
- Loading fallbacks (each logs a warning, nothing throws):
  - colour id no longer in the pool -> the saved colour value is used;
  - other id (hair shape, legwear) no longer in the pool -> re-rolled deterministically from the saved seed;
  - slot missing in the save (slot added later) -> rolled from the saved seed, no warning.
- `generatorVersion` (`AppearanceGenerator.Version`) is bumped when the rolling algorithm changes, so a
  loader can tell old records apart; because ids are stored, old records still load unchanged.
