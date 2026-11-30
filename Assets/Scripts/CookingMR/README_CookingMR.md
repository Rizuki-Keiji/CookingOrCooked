# Cooking MR - mission / spawn / cooking system

New code: Assets/Scripts/CookingMR/  (namespace CookingMR)
Changed:  Assets/Scripts/MenuSensor.cs  (added CloseMenuFromCode() + IsMenuOpen)

## Setup (one time)
1. Tools > Cooking MR > 1. Setup Scene
   - saves your Meta "[BuildingBlock] Cube" (Hand Grab) as Assets/CookingMR/Prefabs/GrabbableItemTemplate.prefab
     -> every spawned placeholder item is a reshaped/recolored clone of it, so it is grabbable with hands
   - creates the "CookingGame" object (MissionManager + HUD + Spawn Menu + Popup + Results)
   - deletes the test eggs and test cube
2. (Optional) Tools > Cooking MR > 2. Generate Editable Content Assets
   - turns the built-in sample items/missions into ScriptableObjects in Assets/CookingMR/ you can edit
3. Save the scene.
(Even without step 1 the game boots itself at runtime, but then the cube is used directly as template.)

## Flow
Salute-swipe menu (existing) > Play > Mission_0 "Tutorial"  -> mission starts, main menu closes
- Top-left HUD: mission name, countdown, NOW step + checklist, feedback line
- Scene starts empty. LEFT PALM UP (hold ~0.6 s) opens the Spawn Menu; poke an item with your index finger
- After the spawn delay the item appears under the menu (items float where you release them)
- Grab one item and touch it to another -> popup with actions (1 right + decoys). Wrong pick = mistake
- Finish all steps -> success; timer runs out / Give Up -> fail
- Result overlay: stars, time, mistakes, per-step OK/--, best run. Every result is saved in PlayerPrefs (ResultStore)

## Keyboard (editor / XR Simulator)
T start Tutorial | M toggle Spawn Menu | 1-9 spawn item | Mouse click presses 3D buttons | B old menu toggle

## Adding content
- ItemDefinition: id, name, optional real prefab (must be grabbable), or placeholder shape/color/size
- MissionDefinition: time limit, spawnable item ids, recipes (A + B + action -> result, consume flags, decoys),
  objectives (SpawnItem / CreateItem / PerformAction). Mission list index N = menu button "Mission_N".

## Tuning
SpawnMenu.invertPalmNormal: tick if the menu opens with the back of the hand up.
CookingManager.floatingItems: off = gravity (use when you have a real table/scene mesh).
HandTouchInput.tipRadius: fingertip press size.


## Update 2: hand gestures + kitchen scene

### Setup
1. Tools > Cooking MR > 1. Setup Scene (if not done yet)
2. Tools > Cooking MR > 2. Build Kitchen Scene  -> creates "Kitchen" (counter, cooktop with a stove burner, cutting board, spawn area, shelf, trash bin). Save the scene.
   - Materials are written to Assets/CookingMR/Materials (URP Lit). Swap meshes/materials freely; keep the KitchenFixture on the burner and KitchenTrash on TrashZone.
   - The kitchen is hidden until a mission starts, then placed in front of you at waist height (KitchenAnchor: frontEdgeDistance, counterBelowEyes).
   - Move it with the "Recenter" button on the counter's front-left corner or the R key. Items on it move along.
   - Items spawn on the counter and fall with gravity. Items that fall on the floor return to the counter. Drop items in the bin to throw them away (no penalty).
   - The burner is a built-in "stove" item, so "Stove Burner" is removed from the Spawn Menu while the kitchen exists.

### Gesture cooking
Touch two items -> pick the action in the popup -> finish it with a hand movement. A progress ring above the item shows progress.
| Gesture | How | Sample use |
|---|---|---|
| Flick | quick downward taps of the held item near the other item | Crack egg (2), Season with salt (3) |
| Stir  | move the held tool in circles around/inside the other item | Whisk (3 turns) |
| Hold  | keep the held item on/over the other item | Fry pan on burner (5 s) |
| Tilt  | tip the held item over (>65 deg) above the other item | Pour, Serve |
Moving the items apart for 4 s, 45 s timeout or the ring's Cancel button cancels without a mistake.
Per recipe: gesture, gestureAmount (turns / flicks / seconds), toolItem (which item you move), gestureHint.
Tuning (thresholds/radii) is on the GestureTask component on CookingGame. Turn all gestures off with CookingManager.useGestures.
Editor/simulator: hold G to perform the current gesture (tap G for flicks).


## Update 3: menu fixes, fried egg tutorial, modular missions

### Menu fixes
- **Menu ran away from your finger**: BodyLockedUI copied every head movement, so leaning in to poke moved the menu away (and it bobbed with your head). It now stays put while you reach for it and only re-centers when you walk (>0.45 m) or turn away (>55 deg), never while a finger/ray is on it.
- **Mission list presses were lost**: a poking finger always wobbles a bit, the Scroll View treated it as a drag and dropped the click. Mission buttons now use `MissionMenuButton`: small scrolls still count as a press, only the centered (fully visible) item can be pressed, and the faded neighbours can no longer be poked by accident (`LevelSnapScroller.pressableAlpha`).
- **Buttons flickered / opened then closed**: poke and ray are separate pointers. `PhysicalMenuButton` now tracks each pointer, and ignores a second click within 0.35 s.
- **Menu closed while pressing**: a fast poke with two fingers out matched the swipe-to-close gesture. The menu can't be swiped closed while a hand is right at it or was just touching it.
- **Closing menu was still pressable**, which could start a mission twice. Input is now blocked during the close animation.
- **Exit > Yes did nothing**: it called `GameManager.QuitGame`, which no longer existed. `QuitGame` is back (on SimulatorHandFix) and also wired at runtime; Exit > No closes the confirm panel.

### Tutorial: Fried Egg
Spawn pan -> spawn egg -> Crack (tap egg down on the pan twice) -> Fry (hold pan on the burner) -> Serve (tilt pan over a plate).
Picking a wrong action, or taking too long on a gesture, turns the food into **Sludge**: you see it for a moment, then the mission fails and the result is saved.

### Modular missions
- `RecipeBook` asset: a shared list of recipes (e.g. Recipes_FriedEgg). Missions reference books instead of copying recipes.
- `MissionDefinition`:
  - `menuIndex`: which `Mission_N` button starts it. `menuLabel`: optional button text. `locked`: placeholder ("Coming soon").
  - `difficulty`: time limit, show hints, number of wrong choices in the popup (`decoyCount`, 0 = only the right answer), `gestureAmountScale` (0.5 = half the stirs/taps/seconds), `maxMistakes`, `forgiving` (never turns into sludge).
  - `failItemIds`: creating one of these items fails the mission (tutorial uses `sludge`). `resultDelaySeconds`: time to look at the result.
  - Objectives have an optional `hint`, shown when the step starts if hints are on.
- Recipes have `failResultItem` (e.g. `sludge`), `failOnWrongAction`, `failOnGestureTimeout`.
- Slots: built-in missions fill Mission_0..4 (0 tutorial, 1 seasoned omelette, 2-4 locked placeholders). Any mission asset with menuIndex N (in the MissionManager list or in a `Resources/CookingMR/Missions` folder) replaces slot N.
- Menu: **Tools > Cooking MR > 3. Generate Editable Content Assets** (writes items, recipe books, all 5 missions) and **4. New Mission From Template** (creates the next free slot and selects it).
- Making a mission easier: open its asset, change `difficulty` (more time, hints on, decoyCount 0 or 1, gestureAmountScale 0.5, forgiving on).

Note: the MissionManager's mission list in the scene was cleared so the new built-in tutorial is used. Your old Mission_Tutorial / Mission_1 assets are untouched but no longer referenced.
