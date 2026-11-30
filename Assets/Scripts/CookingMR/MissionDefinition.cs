using System;
using System.Collections.Generic;
using UnityEngine;

namespace CookingMR
{
    public enum ObjectiveType { SpawnItem, CreateItem, PerformAction }

    // Hand movement that finishes an action after it was chosen in the popup.
    //  Stir  = move the tool in circles around the other item (amount = turns)
    //  Flick = quick downward flicks/taps near the other item (amount = number of flicks), e.g. crack egg, shake salt
    //  Hold  = keep the tool on/over the other item until the ring fills (amount = seconds), e.g. pan on stove
    //  Tilt  = tip the tool over the other item (amount = seconds), e.g. pour, serve
    //  Cook  = keep the pan on the burner; take it off when the ring is GREEN. Too early = undercooked,
    //          late = overcooked (mistake), much too late = burnt (fail item). Uses the 'Cooking time' fields.
    //  Chop  = real knife cuts through the food on the cutting board (amount = number of cuts). The mesh is really sliced
    //          where the blade goes down; piece size/shape gives a score + accuracy %. Fingers near the blade = mistake.
    //  Grind = ulek: rub the pestle (ulekan) around inside the mortar (cobek) (amount = meters of grinding)
    //  Peel  = scrape the knife along the bulb in strokes to peel off the skin (amount = strokes)
    //  Swirl = move the container in small circles, e.g. washing rice (amount = circles)
    //  Scoop = dip the paddle (centong) into the food and lift it out (amount = scoops)
    public enum CookGesture { None, Stir, Flick, Hold, Tilt, Cook, Chop, Grind, Peel, Swirl, Scoop }

    [Serializable]
    public class ObjectiveDefinition
    {
        [TextArea] public string instruction;
        [Tooltip("Extra help shown when this step starts, only if the mission has 'Show Hints' on")]
        [TextArea] public string hint;
        public ObjectiveType type;
        [Tooltip("Item id (SpawnItem / CreateItem) or action name (PerformAction)")]
        public string target;
        public int count = 1;
    }

    // "Bring A and B together" -> popup -> pick 'action' -> A/B become 'resultItem'
    [Serializable]
    public class RecipeDefinition
    {
        public string itemA;
        public string itemB;
        public string action;
        public string resultItem;
        public bool consumeA = true;
        public bool consumeB = true;
        [Tooltip("Wrong choices shown in the popup next to the right one. Picking one counts as a mistake.")]
        public string[] decoyActions;

        [Header("Hand gesture (optional)")]
        public CookGesture gesture = CookGesture.None;
        [Tooltip("Turns (Stir), flicks (Flick) or seconds (Hold / Tilt)")]
        public float gestureAmount = 2f;
        [Tooltip("Item id the player moves during the gesture. Empty = auto (the item that is not consumed, otherwise item A).")]
        public string toolItem;
        [Tooltip("Instruction shown during the gesture. Empty = automatic text.")]
        public string gestureHint;

        [Tooltip("Tilt only: tipping further than this (degrees) spills the contents = a mistake (e.g. rice falling out while draining). 0 = no limit")]
        public float maxTiltAngle = 0f;
        [Tooltip("Extra item spawned next to the result, e.g. give the centong back after plating. Empty = none")]
        public string alsoSpawnItem;

        [Header("Chopping (Chop gesture only)")]
        [Tooltip("Target thickness of each piece in meters (0.005 = 5 mm). Used for the score / accuracy")]
        public float cutSize = 0.005f;
        [Tooltip("Item id the food must lie on while cutting, e.g. 'board' (talenan). Empty = anywhere")]
        public string requiredSurface = "board";

        [Header("Failure (optional)")]
        [Tooltip("Item the food turns into when this step goes wrong, e.g. 'sludge'. Empty = a wrong pick is only a mistake.")]
        public string failResultItem;
        [Tooltip("Picking a wrong action in the popup ruins the food (turns it into the fail item)")]
        public bool failOnWrongAction = true;
        [Tooltip("Running out of time during the hand gesture ruins the food")]
        public bool failOnGestureTimeout = true;

        [Header("Cooking time (Cook gesture only)")]
        [Tooltip("Seconds on the burner until the food is done")]
        public float cookSeconds = 6f;
        [Tooltip("Green window: take it off within this many seconds after it's done = perfect")]
        public float perfectSeconds = 4f;
        [Tooltip("After the green window: overcooked for this many seconds, then it burns (turns into the fail item)")]
        public float burnSeconds = 5f;
        [Tooltip("Optional item for overcooked food. Empty = the normal result, browned, and it counts as a mistake")]
        public string overcookedResultItem;
        [Tooltip("Taken off too early: seconds to put it back on before it counts as undercooked (a mistake)")]
        public float offHeatGrace = 6f;
    }

    // Reusable list of recipes. Several missions can share one book (e.g. "Eggs"),
    // so making a mission easier/harder never means copying recipes.
    [CreateAssetMenu(menuName = "Cooking MR/Recipe Book", fileName = "Recipes_")]
    public class RecipeBook : ScriptableObject
    {
        public List<RecipeDefinition> recipes = new List<RecipeDefinition>();
    }

    // Difficulty knobs. Change these to make a mission easier or harder without touching recipes.
    [Serializable]
    public class MissionDifficulty
    {
        [Tooltip("0 = no time limit")]
        public float timeLimitSeconds = 300f;
        [Tooltip("Show each step's extra hint when it starts")]
        public bool showHints = true;
        [Tooltip("How many wrong choices the popup shows next to the right one. -1 = all the recipe has, 0 = only the right answer")]
        public int decoyCount = -1;
        [Tooltip("Multiplies gesture amounts (turns, taps, seconds). 0.5 = half the work, 2 = double")]
        public float gestureAmountScale = 1f;
        [Tooltip("Each mistake removes this many seconds from the remaining time (adds them when there is no time limit). Mistakes never end the mission by themselves")]
        public float mistakeTimePenalty = 10f;
        [HideInInspector] public int maxMistakes = 0; // old hard limit, no longer used
        [Tooltip("Ignore the recipes' fail items: wrong picks are just mistakes, food never turns to sludge")]
        public bool forgiving = false;
    }

    [CreateAssetMenu(menuName = "Cooking MR/Mission Definition", fileName = "Mission_")]
    public class MissionDefinition : ScriptableObject
    {
        [Header("Menu")]
        [Tooltip("Which menu button starts this mission: 0 = 'Mission_0' (Tutorial), 1 = 'Mission_1' ... -1 = use its position in the MissionManager list")]
        public int menuIndex = -1;
        [Tooltip("Optional text for the menu button. Empty = keep the button's current text")]
        public string menuLabel;
        [Tooltip("Placeholder: the button shows 'Coming soon' instead of starting. Untick once the mission has content")]
        public bool locked = false;
        [Tooltip("Free play: no objectives, no timer, everything spawnable. The dish stays on the table")]
        public bool freePlay = false;

        [Header("Mission")]
        public string missionName = "Tutorial";
        [TextArea] public string description;
        [Tooltip("Kept for older assets. Used only when Difficulty time limit is negative")]
        public float timeLimitSeconds = 300f;
        public MissionDifficulty difficulty = new MissionDifficulty();

        [Tooltip("Item ids the player may spawn from the Spawn Menu in this mission")]
        public List<string> spawnableItemIds = new List<string>();
        [Tooltip("Shared recipe books used by this mission")]
        public List<RecipeBook> recipeBooks = new List<RecipeBook>();
        [Tooltip("Extra recipes only for this mission")]
        public List<RecipeDefinition> recipes = new List<RecipeDefinition>();
        public List<ObjectiveDefinition> objectives = new List<ObjectiveDefinition>();

        [Header("Failure")]
        [Tooltip("Items that mean the food was ruined, e.g. 'sludge'. Making one counts as a mistake; the player bins it and redoes the step")]
        public List<string> failItemIds = new List<string>();
        [Tooltip("Old behaviour: making one of the items above ends the mission at once. Off = it is only counted as a mistake (costs time)")]
        public bool ruinedFoodFailsMission = false;
        [Tooltip("Seconds to look at the result (e.g. the sludge) before the result screen")]
        public float resultDelaySeconds = 2.5f;

        public float TimeLimit => difficulty != null && difficulty.timeLimitSeconds >= 0 ? difficulty.timeLimitSeconds : timeLimitSeconds;

        public List<RecipeDefinition> AllRecipes()
        {
            var all = new List<RecipeDefinition>();
            if (recipeBooks != null) foreach (var b in recipeBooks) if (b != null && b.recipes != null) all.AddRange(b.recipes);
            if (recipes != null) all.AddRange(recipes);
            return all;
        }
    }
}
