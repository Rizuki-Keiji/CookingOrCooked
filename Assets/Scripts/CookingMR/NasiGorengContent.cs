using System.Collections.Generic;
using UnityEngine;

namespace CookingMR
{
    // Mission 5: Nasi Goreng. Prep the bumbu, saute it in the wajan (wok), add egg and cold rice, kecap,
    // then the WOK TOSS skill (see WokToss) and serve hot.
    public static partial class DefaultCookingContent
    {
        public static List<ItemDefinition> NasiGorengItems()
        {
            Color wokC = Hex("#1F1F21"), handle = Hex("#3A2A1E"), plateC = Hex("#F5F5F5"), bowlC = Hex("#8EC5E8");
            Vector3 wok = new Vector3(0.3f, 0.06f, 0.3f), plate = new Vector3(0.22f, 0.02f, 0.22f), bowl = new Vector3(0.14f, 0.065f, 0.14f);
            Color fried = Hex("#8A4B22"), kecapRice = Hex("#9A5A2A");
            ItemDefinition Wok(string id, string name, FoodLook look, Color food) => Look(Food(Item(id, name, ItemShape.Pan, wokC, wok), look, food, food), handle, 0.55f, 0.4f);
            return new List<ItemDefinition>
            {
                Look(Item("wok", "Wajan", ItemShape.Pan, wokC, wok), handle, 0.55f, 0.4f),
                Look(Item("kecap", "Kecap Manis", ItemShape.Shaker, Hex("#2A1A12"), new Vector3(0.05f, 0.14f, 0.05f)), Hex("#C8102E"), 0.8f),
                Look(Food(Item("leftover_rice", "Nasi Dingin", ItemShape.Bowl, bowlC, bowl), FoodLook.Rice, Hex("#F6F3EA"), Hex("#F6F3EA")), bowlC, 0.6f),
                Wok("wok_bumbu1",   "Wajan + Bawang Merah", FoodLook.Blob, Hex("#D9A7BC")),
                Wok("wok_bumbu2",   "Wajan + Bawang",       FoodLook.Blob, Hex("#E3C3B0")),
                Wok("wok_bumbu",    "Wajan + Bumbu",        FoodLook.Blob, Hex("#D9776E")),
                Wok("wok_tumis",    "Bumbu Tumis",          FoodLook.Blob, Hex("#C98A4A")),
                Wok("wok_egg",      "Bumbu + Telur",        FoodLook.Blob, Hex("#F2C14E")),
                Wok("wok_scramble", "Telur Orak-arik",      FoodLook.Blob, Hex("#E8B13A")),
                Wok("wok_rice",     "Nasi di Wajan",        FoodLook.Rice, Hex("#F1E6C8")),
                Wok("wok_kecap",    "Nasi + Kecap",         FoodLook.Rice, kecapRice),
                Wok("wok_crowded",  "Wajan Penuh Nasi",     FoodLook.Rice, kecapRice),
                Wok(WokToss.ResultId, "Nasi Goreng di Wajan", FoodLook.Rice, fried),
                Look(Food(Item("nasi_goreng", "Nasi Goreng", ItemShape.Plate, plateC, plate), FoodLook.Rice, fried, fried), plateC, 0.8f),
            };
        }

        public static RecipeBook NasiGorengBook()
        {
            var b = ScriptableObject.CreateInstance<RecipeBook>();
            b.name = "Recipes_NasiGoreng";
            b.recipes = new List<RecipeDefinition>
            {
                // Bumbu prep (the knife gets dirty: wash it between ingredients)
                G(R("shallot", "knife", "Peel", "peeled_shallot", true, false, "Slice", "Grind"), CookGesture.Peel, 3f, "knife", "Scrape the knife along the shallot 3 times to peel off the skin"),
                Chop(R("peeled_shallot", "knife", "Slice", "sliced_shallot", true, false, "Peel", "Grind"), 5, 0.004f),
                G(R("garlic", "knife", "Smash (geprek)", "smashed_garlic", true, false, "Slice", "Peel"), CookGesture.Flick, 1f, "knife", "Slam the flat of the knife down on the garlic once"),
                G(R("smashed_garlic", "knife", "Peel", "peeled_garlic", true, false, "Slice"), CookGesture.Peel, 2f, "knife", "Scrape the loose skin off with the knife (2 strokes)"),
                Chop(R("peeled_garlic", "knife", "Mince", "minced_garlic", true, false, "Peel"), 6, 0.003f),
                Chop(R("chili", "knife", "Slice", "sliced_chili", true, false, "Peel", "Grind"), 5, 0.006f),
                // Into the wok
                R("sliced_shallot", "wok", "Add to wok", "wok_bumbu1", true, true, "Boil"),
                R("minced_garlic", "wok_bumbu1", "Add to wok", "wok_bumbu2", true, true, "Boil"),
                R("sliced_chili", "wok_bumbu2", "Add to wok", "wok_bumbu", true, true, "Boil"),
                // Saute: burnt garlic = bitter (overcooked) or burnt (fail)
                Fail(Cook(R("wok_bumbu", "stove", "Sauté (tumis)", "wok_tumis", true, false, "Boil", "Freeze"), "wok_bumbu", 6f, 4f, 5f), BurntPan),
                Fail(G(R("egg", "wok_tumis", "Crack", "wok_egg", true, true, "Chop", "Boil"), CookGesture.Flick, 2, "egg", "Tap the egg on the wok rim 2 times")),
                G(R("wok_egg", "centong", "Scramble", "wok_scramble", true, false, "Chop", "Pour"), CookGesture.Stir, 2f, "centong", "Stir the egg quickly with the centong (2 turns)"),
                G(R("leftover_rice", "wok_scramble", "Add rice", "wok_rice", true, true, "Boil", "Chop"), CookGesture.Tilt, 1.2f, "leftover_rice", "Tip the bowl of cold rice into the wok"),
                G(R("kecap", "wok_rice", "Pour kecap", "wok_kecap", false, true, "Chop"), CookGesture.Tilt, 1f, "kecap", "Tilt the kecap bottle over the rice"),
                G(R("salt", "wok_kecap", "Season", "wok_kecap", false, true, "Boil"), CookGesture.Flick, 2f, "salt", "Shake the salt over the rice 2 times"),
                G(R("pepper", "wok_kecap", "Season", "wok_kecap", false, true, "Boil"), CookGesture.Flick, 2f, "pepper", "Shake the pepper over the rice 2 times"),
                // Too much rice: the wok gets crowded (soggy unless the heat is high)
                G(R("leftover_rice", "wok_kecap", "Add more rice", "wok_crowded", true, true, "Chop"), CookGesture.Tilt, 1f, "leftover_rice", "Tip the extra rice into the wok"),
                // (wok toss happens on the burner, see WokToss)
                G(R(WokToss.ResultId, "plate", "Serve", "nasi_goreng", true, true, "Pour back"), CookGesture.Tilt, 1f, WokToss.ResultId, "Tilt the wok over the plate until the nasi goreng slides onto it"),
            };
            return b;
        }

        public static MissionDefinition NasiGoreng()
        {
            var m = ScriptableObject.CreateInstance<MissionDefinition>();
            m.name = "Mission_5_NasiGoreng";
            m.menuIndex = 5;
            m.menuLabel = "Nasi Goreng";
            m.missionName = "Mission 5: Nasi Goreng";
            m.description = "Prep the bumbu, saute it in the wajan, add egg, cold rice and kecap, then toss it on high heat. Low heat or a crowded wok makes soggy rice.";
            m.difficulty = new MissionDifficulty { timeLimitSeconds = 540, showHints = true, decoyCount = -1, gestureAmountScale = 1f, mistakeTimePenalty = 10f };
            m.spawnableItemIds = new List<string> { "shallot", "garlic", "chili", "knife", "board", "wok", "stove", "egg", "centong", "leftover_rice", "kecap", "salt", "plate" };
            m.recipeBooks = new List<RecipeBook> { NasiGorengBook() };
            m.failItemIds = new List<string> { Sludge, BurntPan };
            m.objectives = new List<ObjectiveDefinition>
            {
                O(ObjectiveType.CreateItem, "sliced_shallot", "Peel a Bawang Merah, then slice it thin on the Talenan (5 cuts)."),
                O(ObjectiveType.CreateItem, "minced_garlic", "Geprek and peel a Bawang Putih, then mince it.", "The knife is dirty from the shallot: turn on the sink tap and hold the knife under the water first."),
                O(ObjectiveType.CreateItem, "sliced_chili", "Wash the knife again, then slice a Cabai Merah."),
                O(ObjectiveType.CreateItem, "wok_bumbu", "Put the shallot, garlic and chili into the Wajan, in that order."),
                O(ObjectiveType.CreateItem, "wok_tumis", "Saute (tumis) on a lit burner. Take it off when the ring is GREEN.", "Burnt garlic turns bitter. Don't leave it too long."),
                O(ObjectiveType.CreateItem, "wok_egg", "Crack an egg into the bumbu."),
                O(ObjectiveType.CreateItem, "wok_scramble", "Scramble the egg with the Centong."),
                O(ObjectiveType.CreateItem, "wok_rice", "Add ONE bowl of Nasi Dingin.", "Only one portion. A crowded wok steams the rice and makes it soggy."),
                O(ObjectiveType.CreateItem, "wok_kecap", "Pour Kecap Manis over the rice. Add a little salt to taste."),
                O(ObjectiveType.CreateItem, WokToss.ResultId, "WOK TOSS: put the wajan on a HIGH burner, flick it up and catch the rice. Keep tossing until it's fried.", "Toss when it's hot (green temperature). Don't tip the wok too far or rice spills."),
                O(ObjectiveType.CreateItem, "nasi_goreng", "Serve it on a plate while it's hot."),
            };
            return m;
        }
    }
}
