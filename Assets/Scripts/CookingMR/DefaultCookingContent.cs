using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CookingMR
{
    // Built-in sample content so the game runs with zero setup.
    // Tools > Cooking MR > 3. Generate Editable Content Assets turns this into editable assets
    // (items, recipe books and missions). Any mission asset with menuIndex N replaces built-in slot N.
    public static partial class DefaultCookingContent
    {
        public const string Sludge = "sludge";
        public const int MenuSlots = 6; // Mission_0 ... Mission_5 (Mission_5 button is added at runtime if missing)

        static ItemDefinition Item(string id, string name, ItemShape shape, Color c, Vector3 size)
        {
            var d = ScriptableObject.CreateInstance<ItemDefinition>();
            d.name = "Item_" + id; d.id = id; d.displayName = name; d.shape = shape; d.color = c; d.size = size;
            return d;
        }

        static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        public const string BurntPan = "burnt_pan";

        static ItemDefinition Look(ItemDefinition d, Color second, float smooth = 0.4f, float metal = 0f)
        { d.secondaryColor = second; d.smoothness = smooth; d.metallic = metal; return d; }

        static ItemDefinition Food(ItemDefinition d, FoodLook look, Color c, Color c2)
        { d.food = look; d.foodColor = c; d.foodSecondaryColor = c2; return d; }

        static ItemDefinition Liquid(ItemDefinition d, FluidPreset p, string emptyId, int droplets = 26)
        { d.fluid = new FluidSettings { preset = p, emptyContainerId = emptyId, droplets = droplets }; return d; }

        public static List<ItemDefinition> Items()
        {
            Color panC = Hex("#2E2E30"), handle = Hex("#4A3020"), bowlC = Hex("#8EC5E8"), plateC = Hex("#F5F5F5");
            Vector3 bowl = new Vector3(0.14f, 0.065f, 0.14f), pan = new Vector3(0.22f, 0.04f, 0.22f), plate = new Vector3(0.22f, 0.02f, 0.22f);
            Color white = Hex("#FFF8EC"), yolk = Hex("#FFB21E"), omelette = Hex("#F0B840");
            return new List<ItemDefinition>
            {
                Item("egg",            "Egg",               ItemShape.Egg,    Hex("#F3E6CF"), new Vector3(0.045f, 0.058f, 0.045f)),
                Item("bowl",           "Bowl",              ItemShape.Bowl,   bowlC, bowl),
                Look(Item("whisk",     "Whisk",             ItemShape.Whisk,  Hex("#C9CED6"), new Vector3(0.06f, 0.25f, 0.06f)), Hex("#303030"), 0.8f, 0.9f),
                Look(Item("salt",      "Salt",              ItemShape.Shaker, Hex("#FFFFFF"), new Vector3(0.04f, 0.085f, 0.04f)), Hex("#B8BCC2"), 0.7f, 0.8f),
                Look(Item("pepper",    "Pepper",            ItemShape.Shaker, Hex("#3A3A3A"), new Vector3(0.04f, 0.085f, 0.04f)), Hex("#B8BCC2"), 0.7f, 0.8f),
                Item("sponge",         "Sponge",            ItemShape.Cube,   Hex("#F7D44C"), new Vector3(0.09f, 0.035f, 0.06f)),
                Look(Item("mop",       "Mop",               ItemShape.Stick,  Hex("#5DA9E9"), new Vector3(0.035f, 0.6f, 0.035f)), Hex("#EDEDED"), 0.3f, 0f),
                Look(Item("spatula",   "Spatula (Sutil)",   ItemShape.Paddle, Hex("#BFC4CA"), new Vector3(0.075f, 0.012f, 0.28f)), Hex("#2B2B2B"), 0.7f, 0.8f),
                Look(Item("pan",       "Frying Pan",        ItemShape.Pan,    panC, pan), handle, 0.6f, 0.3f),
                Item("stove",          "Stove Burner",      ItemShape.Board,  Hex("#8B2E2E"), new Vector3(0.26f, 0.03f, 0.26f)),
                Look(Item("plate",     "Plate",             ItemShape.Plate,  plateC, plate), plateC, 0.8f),
                Liquid(Item("cracked_egg", "Egg in Bowl",   ItemShape.Bowl,   bowlC, bowl), FluidPreset.RawEgg, "bowl", 22),
                Liquid(Item("beaten_egg",  "Beaten Egg",    ItemShape.Bowl,   bowlC, bowl), FluidPreset.BeatenEgg, "bowl"),
                Liquid(Item("seasoned_egg","Seasoned Egg",  ItemShape.Bowl,   bowlC, bowl), FluidPreset.BeatenEgg, "bowl"),
                Look(Liquid(Item("egg_in_pan", "Raw Egg in Pan", ItemShape.Pan, panC, pan), FluidPreset.RawEgg, "pan", 22), handle, 0.6f, 0.3f),
                Look(Liquid(Item("egg_mix_pan", "Egg Mix in Pan", ItemShape.Pan, panC, pan), FluidPreset.BeatenEgg, "pan", 30), handle, 0.6f, 0.3f),
                Look(Food(Item("omelette_pan", "Omelette in Pan", ItemShape.Pan, panC, pan), FoodLook.Omelette, omelette, omelette), handle, 0.6f, 0.3f),
                Look(Food(Item("omelette",     "Omelette",        ItemShape.Plate, plateC, plate), FoodLook.Omelette, omelette, omelette), plateC, 0.8f),
                // Fried egg tutorial
                Look(Food(Item("fried_egg_pan","Fried Egg in Pan",ItemShape.Pan, panC, pan), FoodLook.FriedEgg, white, yolk), handle, 0.6f, 0.3f),
                Look(Food(Item("fried_egg",    "Fried Egg",       ItemShape.Plate, plateC, plate), FoodLook.FriedEgg, white, yolk), plateC, 0.8f),
                // Liquids / extra tools (add their ids to a mission's spawnable list to use them)
                Look(Item("cup",       "Cup",               ItemShape.Cup,    Hex("#D8E6EE"), new Vector3(0.075f, 0.1f, 0.075f)), Hex("#D8E6EE"), 0.9f),
                Look(Liquid(Item("water", "Cup of Water",   ItemShape.Cup,    Hex("#D8E6EE"), new Vector3(0.075f, 0.1f, 0.075f)), FluidPreset.Water, "cup", 30), Hex("#D8E6EE"), 0.9f),
                Look(Item("pot",       "Pot",               ItemShape.Pot,    Hex("#9AA0A8"), new Vector3(0.2f, 0.12f, 0.2f)), Hex("#2A2A2A"), 0.7f, 0.8f),
                Look(Liquid(Item("pot_water", "Pot of Water", ItemShape.Pot,  Hex("#9AA0A8"), new Vector3(0.2f, 0.12f, 0.2f)), FluidPreset.Water, "pot", 40), Hex("#2A2A2A"), 0.7f, 0.8f),
                // Drinking glass (gelas): fill it at the sink tap, then pour it where you need it
                Look(Item("glass",     "Gelas",             ItemShape.Cup,    Hex("#E6F2F7"), new Vector3(0.068f, 0.12f, 0.068f)), Hex("#E6F2F7"), 0.95f),
                Look(Liquid(Item("glass_water", "Gelas Air", ItemShape.Cup,   Hex("#E6F2F7"), new Vector3(0.068f, 0.12f, 0.068f)), FluidPreset.Water, "glass", 30), Hex("#E6F2F7"), 0.95f),
                // What failed food turns into
                Item(Sludge,           "Sludge",            ItemShape.Blob,   Hex("#5E6B3A"), new Vector3(0.13f, 0.045f, 0.13f)),
                Look(Food(Item(BurntPan, "Burnt Food in Pan", ItemShape.Pan, panC, pan), FoodLook.Blob, Hex("#1C1714"), Hex("#1C1714")), handle, 0.6f, 0.3f),
            }.Concat(IndonesianItems()).Concat(NasiGorengItems()).ToList();
        }

        public const string BurntRice = "burnt_rice";

        // Knife work, cobek & ulekan, rice washing and plating (Mission 2: Nasi & Sambal)
        public static List<ItemDefinition> IndonesianItems()
        {
            Color potC = Hex("#9AA0A8"), potH = Hex("#2A2A2A"), stone = Hex("#55524E"), plateC = Hex("#F5F5F5");
            Vector3 pot = new Vector3(0.2f, 0.12f, 0.2f), cobek = new Vector3(0.19f, 0.05f, 0.19f), plate = new Vector3(0.22f, 0.02f, 0.22f);
            Color rice = Hex("#F6F3EA"), cookedRice = Hex("#FFFFFA");
            ItemDefinition Inside(ItemDefinition d, Color inner) { d.foodColor = inner; return d; }
            ItemDefinition Pot(string id, string name) => Look(Item(id, name, ItemShape.Pot, potC, pot), potH, 0.7f, 0.8f);
            ItemDefinition Cobek(string id, string name, Color food) => Look(Food(Item(id, name, ItemShape.Bowl, stone, cobek), FoodLook.Blob, food, food), stone, 0.15f);
            var cloudy = new FluidSettings { preset = FluidPreset.Custom, color = Hex("#E8E6DC"), viscosity = 0.1f, cohesion = 0.05f, droplets = 34 };
            return new List<ItemDefinition>
            {
                // Tools
                Look(Item("knife",   "Pisau",    ItemShape.Knife,  Hex("#C9CED6"), new Vector3(0.025f, 0.045f, 0.30f)), Hex("#3B2A1E"), 0.85f, 0.9f),
                Look(Item("board",   "Talenan",  ItemShape.Board,  Hex("#C89B6A"), new Vector3(0.32f, 0.02f, 0.22f)), Hex("#C89B6A"), 0.2f),
                Heavy(Look(Item("cobek",   "Cobek",    ItemShape.Bowl,   stone, cobek), stone, 0.15f), 2.5f, 3f),
                Heavy(Look(Item("ulekan",  "Ulekan",   ItemShape.Stick,  Hex("#66625D"), new Vector3(0.035f, 0.13f, 0.035f)), stone, 0.15f), 0.5f, 1.8f),
                Look(Item("centong", "Centong",  ItemShape.Paddle, Hex("#F2F2F0"), new Vector3(0.07f, 0.02f, 0.22f)), Hex("#F2F2F0"), 0.6f),
                Look(Item("strainer","Saringan", ItemShape.Bowl,   Hex("#B8BCC2"), new Vector3(0.16f, 0.06f, 0.16f)), Hex("#B8BCC2"), 0.8f, 0.8f),
                // Ingredients (foodColor = the inside, shown on cut faces)
                Inside(Look(Item("shallot",        "Bawang Merah",          ItemShape.Bulb, Hex("#8E3B5A"), new Vector3(0.045f, 0.05f, 0.045f)), Hex("#D9C3A0"), 0.5f), Hex("#EBC2D4")),
                Inside(Look(Item("peeled_shallot", "Bawang Merah (kupas)",  ItemShape.Bulb, Hex("#C76A8E"), new Vector3(0.042f, 0.047f, 0.042f)), Hex("#E9D8C0"), 0.7f), Hex("#F3D3E2")),
                Look(Item("sliced_shallot", "Irisan Bawang Merah", ItemShape.Slices, Hex("#B04A78"), new Vector3(0.08f, 0.02f, 0.08f)), Hex("#F1DCE6"), 0.55f),
                Inside(Look(Item("garlic",         "Bawang Putih",          ItemShape.Bulb, Hex("#EDE6D6"), new Vector3(0.04f, 0.045f, 0.04f)), Hex("#CDB894"), 0.4f), Hex("#FBF4DA")),
                Look(Item("smashed_garlic", "Bawang Putih (geprek)", ItemShape.Blob, Hex("#E3D9C2"), new Vector3(0.045f, 0.02f, 0.045f)), Hex("#E3D9C2"), 0.3f),
                Inside(Look(Item("peeled_garlic",  "Bawang Putih (kupas)",  ItemShape.Blob, Hex("#F6EFC9"), new Vector3(0.04f, 0.02f, 0.04f)), Hex("#F6EFC9"), 0.6f), Hex("#FFF8DD")),
                Item("minced_garlic", "Bawang Putih Cincang", ItemShape.Blob, Hex("#F6EFC9"), new Vector3(0.05f, 0.012f, 0.05f)),
                Inside(Look(Item("chili",          "Cabai Merah",           ItemShape.Log,  Hex("#C8102E"), new Vector3(0.11f, 0.018f, 0.018f)), Hex("#2E7D32"), 0.8f), Hex("#F27A6A")),
                Look(Item("sliced_chili", "Irisan Cabai", ItemShape.Slices, Hex("#C8102E"), new Vector3(0.07f, 0.015f, 0.07f)), Hex("#F2E3B0"), 0.6f),
                // Cobek stages
                Cobek("cobek_shallot", "Cobek + Bawang Merah", Hex("#D08AA6")),
                Cobek("cobek_bawang",  "Cobek + Bawang",       Hex("#E0B6C2")),
                Cobek("cobek_bumbu",   "Cobek + Bumbu",        Hex("#D9776E")),
                Cobek("sambal",        "Sambal Bawang",        Hex("#B3261E")),
                // Rice
                Food(Pot("pot_rice",   "Beras di Panci"), FoodLook.Rice, rice, rice),
                Food(Liquid(Pot("rice_wash", "Beras + Air"), FluidPreset.Water, "pot_rice", 34), FoodLook.Rice, rice, rice),
                WithFluid(Food(Pot("rice_rinsed", "Air Cucian Beras"), FoodLook.Rice, rice, rice), cloudy),
                Food(Pot("washed_rice", "Beras Dicuci"), FoodLook.Rice, rice, rice),
                Food(Liquid(Pot("rice_ready", "Beras + Air (siap masak)"), FluidPreset.Water, "washed_rice", 34), FoodLook.Rice, rice, rice),
                Food(Pot("cooked_rice", "Nasi di Panci"), FoodLook.Rice, cookedRice, cookedRice),
                Food(Pot(BurntRice,     "Nasi Gosong"), FoodLook.Rice, Hex("#2A1E16"), Hex("#2A1E16")),
                Look(Food(Item("centong_rice", "Centong + Nasi", ItemShape.Paddle, Hex("#F2F2F0"), new Vector3(0.07f, 0.02f, 0.22f)), FoodLook.Rice, cookedRice, cookedRice), Hex("#F2F2F0"), 0.6f),
                Look(Food(Item("nasi_plate", "Nasi Putih", ItemShape.Plate, plateC, plate), FoodLook.Rice, cookedRice, cookedRice), plateC, 0.8f),
            }.Concat(SambalItems()).ToList();
        }

        // Mission 3: Sambal Ulek (cobek & ulekan)
        public static List<ItemDefinition> SambalItems()
        {
            Color stone = Hex("#55524E");
            Vector3 cobek = new Vector3(0.19f, 0.05f, 0.19f);
            ItemDefinition Inside(ItemDefinition d, Color inner) { d.foodColor = inner; return d; }
            ItemDefinition Cobek(string id, string name, Color food) { var d = Look(Food(Item(id, name, ItemShape.Bowl, stone, cobek), FoodLook.Blob, food, food), stone, 0.15f); d.massKg = 2.6f; return d; }
            return new List<ItemDefinition>
            {
                Inside(Look(Item("rawit",  "Cabai Rawit",   ItemShape.Log,    Hex("#E3261B"), new Vector3(0.045f, 0.009f, 0.009f)), Hex("#2E7D32"), 0.8f), Hex("#F5A08A")),
                Inside(Look(Item("tomato", "Tomat",         ItemShape.Sphere, Hex("#D7301F"), new Vector3(0.06f, 0.055f, 0.06f)), Hex("#2E7D32"), 0.75f), Hex("#F06A4E")),
                Item("tomato_cut",  "Tomat Potong",          ItemShape.Blob, Hex("#E0442E"), new Vector3(0.07f, 0.03f, 0.07f)),
                Item("chili_rough", "Cabai Potong Kasar",    ItemShape.Blob, Hex("#C8102E"), new Vector3(0.07f, 0.018f, 0.07f)),
                Look(Item("terasi",       "Terasi",          ItemShape.Cube, Hex("#5A3A2A"), new Vector3(0.03f, 0.012f, 0.03f)), Hex("#5A3A2A"), 0.2f),
                Look(Item("terasi_bakar", "Terasi Bakar",    ItemShape.Cube, Hex("#3A2418"), new Vector3(0.03f, 0.012f, 0.03f)), Hex("#3A2418"), 0.1f),
                Cobek("cobek_s1", "Cobek + Bawang Merah",        Hex("#D9A7BC")),
                Cobek("cobek_s2", "Cobek + Bawang",              Hex("#E6C3CF")),
                Cobek("cobek_s3", "Cobek + Cabai Rawit",         Hex("#E07A6C")),
                Cobek("cobek_s4", "Cobek + Cabai",               Hex("#D9574A")),
                Cobek("cobek_s5", "Bumbu + Garam",               Hex("#D45246")),
                Cobek("sambal_kasar", "Sambal Kasar",            Hex("#C2382B")),
                Cobek("cobek_s6", "Sambal + Tomat",              Hex("#D2402E")),
                Cobek("cobek_s7", "Sambal + Tomat + Terasi",     Hex("#A8382A")),
                Cobek("sambal_ulek", "Sambal Terasi",            Hex("#9E2A1E")),
            };
        }

        // Fixed weight (kg) and steadiness (inertia multiplier) instead of the automatic values
        static ItemDefinition Heavy(ItemDefinition d, float kg, float inertia) { d.massKg = kg; d.inertiaScale = inertia; return d; }

        static ItemDefinition WithFluid(ItemDefinition d, FluidSettings f) { d.fluid = f; return d; }

        static RecipeDefinition R(string a, string b, string action, string result, bool consumeA, bool consumeB, params string[] decoys)
            => new RecipeDefinition { itemA = a, itemB = b, action = action, resultItem = result, consumeA = consumeA, consumeB = consumeB, decoyActions = decoys };

        static RecipeDefinition G(RecipeDefinition r, CookGesture g, float amount, string tool, string hint)
        { r.gesture = g; r.gestureAmount = amount; r.toolItem = tool; r.gestureHint = hint; return r; }

        static RecipeDefinition Fail(RecipeDefinition r, string failItem = Sludge) { r.failResultItem = failItem; return r; }

        // Real stove timing: done after 'cook' s, perfect for 'perfect' s, burns 'burn' s later
        static RecipeDefinition Cook(RecipeDefinition r, string tool, float cook, float perfect, float burn)
        {
            r.gesture = CookGesture.Cook; r.toolItem = tool; r.cookSeconds = cook; r.perfectSeconds = perfect; r.burnSeconds = burn;
            r.gestureHint = "Keep the pan on the burner. Take it off when the ring is GREEN";
            r.failResultItem = BurntPan; r.failOnWrongAction = false; r.failOnGestureTimeout = true;
            return r;
        }

        // ---------- Recipe books ----------
        public static RecipeBook FriedEggBook()
        {
            var b = ScriptableObject.CreateInstance<RecipeBook>();
            b.name = "Recipes_FriedEgg";
            b.recipes = new List<RecipeDefinition>
            {
                Fail(G(R("egg", "pan", "Crack", "egg_in_pan", true, true, "Chop", "Boil"), CookGesture.Flick, 2, "egg", "Tap the egg down on the pan 2 times")),
                Cook(R("egg_in_pan", "stove", "Fry", "fried_egg_pan", true, false, "Boil", "Freeze"), "egg_in_pan", 6f, 4f, 6f),
                Fail(G(R("fried_egg_pan", "plate", "Serve", "fried_egg", true, true, "Pour back", "Chop"), CookGesture.Tilt, 1f, "fried_egg_pan", "Hold the pan over the plate and tilt it until the egg slides out and drops on the plate")),
            };
            return b;
        }

        public static RecipeBook OmeletteBook()
        {
            var b = ScriptableObject.CreateInstance<RecipeBook>();
            b.name = "Recipes_Omelette";
            b.recipes = new List<RecipeDefinition>
            {
                G(R("egg", "bowl", "Crack", "cracked_egg", true, true, "Boil", "Chop"), CookGesture.Flick, 2, "egg", "Tap the egg down on the bowl rim 2 times"),
                G(R("cracked_egg", "whisk", "Whisk", "beaten_egg", true, false, "Fry", "Slice"), CookGesture.Stir, 3, "whisk", "Stir the whisk in circles inside the bowl (3 turns)"),
                G(R("beaten_egg", "salt", "Season", "seasoned_egg", true, false, "Boil"), CookGesture.Flick, 3, "salt", "Shake the salt over the bowl 3 times"),
                G(R("beaten_egg", "pan", "Pour", "egg_mix_pan", true, true, "Chop"), CookGesture.Tilt, 1.5f, "beaten_egg", "Tilt the bowl over the pan to pour"),
                G(R("seasoned_egg", "pan", "Pour", "egg_mix_pan", true, true, "Chop"), CookGesture.Tilt, 1.5f, "seasoned_egg", "Tilt the bowl over the pan to pour"),
                Cook(R("egg_mix_pan", "stove", "Fry", "omelette_pan", true, false, "Boil", "Freeze"), "egg_mix_pan", 7f, 3f, 5f),
                G(R("omelette_pan", "plate", "Serve", "omelette", true, true, "Pour back"), CookGesture.Tilt, 1f, "omelette_pan", "Hold the pan over the plate and tilt it until the omelette slides out onto the plate"),
            };
            return b;
        }

        static RecipeDefinition Chop(RecipeDefinition r, int cuts, float sizeMeters, string surface = "board")
        {
            r.gesture = CookGesture.Chop; r.gestureAmount = cuts; r.toolItem = "knife"; r.cutSize = sizeMeters; r.requiredSurface = surface;
            return r;
        }

        static RecipeDefinition Extra(RecipeDefinition r, string alsoSpawn = null, float maxTilt = 0f) { r.alsoSpawnItem = alsoSpawn; r.maxTiltAngle = maxTilt; return r; }

        public static RecipeBook IndonesianBook()
        {
            var b = ScriptableObject.CreateInstance<RecipeBook>();
            b.name = "Recipes_NasiSambal";
            var cook = Cook(R("rice_ready", "stove", "Cook rice", "cooked_rice", true, false, "Fry", "Freeze"), "rice_ready", 10f, 5f, 6f);
            cook.failResultItem = BurntRice;
            cook.gestureHint = "Keep the pot on the burner. Take it off when the ring is GREEN";
            b.recipes = new List<RecipeDefinition>
            {
                // Washing rice and draining
                Extra(G(R("water", "pot_rice", "Pour water", "rice_wash", true, true, "Chop", "Fry"), CookGesture.Tilt, 1.5f, "water", "Tilt the cup over the pot to pour water on the rice"), "cup"),
                G(R("rice_wash", "strainer", "Wash rice", "rice_rinsed", true, false, "Fry", "Slice"), CookGesture.Swirl, 3f, "rice_wash", "Hold the pot over the strainer and swirl it in small circles (3 times)"),
                Extra(G(R("rice_rinsed", "strainer", "Drain", "washed_rice", true, false, "Stir", "Boil"), CookGesture.Tilt, 1.5f, "rice_rinsed", "Tilt the pot GENTLY over the strainer to drain. Tip it too far and the rice falls out"), null, 115f),
                Extra(G(R("water", "washed_rice", "Pour water", "rice_ready", true, true, "Chop"), CookGesture.Tilt, 1.5f, "water", "Pour fresh water on the washed rice"), "cup"),
                Extra(G(R("glass_water", "pot_rice", "Pour water", "rice_wash", true, true, "Chop", "Fry"), CookGesture.Tilt, 1.5f, "glass_water", "Tilt the glass over the pot to pour water on the rice"), "glass"),
                Extra(G(R("glass_water", "washed_rice", "Pour water", "rice_ready", true, true, "Chop"), CookGesture.Tilt, 1.5f, "glass_water", "Pour fresh water on the washed rice"), "glass"),
                cook,
                // Knife work: peel, geprek, chop (real slicing + score)
                G(R("shallot", "knife", "Peel", "peeled_shallot", true, false, "Slice", "Grind"), CookGesture.Peel, 3f, "knife", "Scrape the knife along the shallot 3 times to peel off the skin"),
                Chop(R("peeled_shallot", "knife", "Slice", "sliced_shallot", true, false, "Peel", "Grind"), 5, 0.005f),
                Chop(R("chili", "knife", "Slice", "sliced_chili", true, false, "Peel", "Grind"), 5, 0.008f),
                G(R("garlic", "knife", "Smash (geprek)", "smashed_garlic", true, false, "Slice", "Peel"), CookGesture.Flick, 1f, "knife", "Slam the flat of the knife down on the garlic once"),
                G(R("smashed_garlic", "knife", "Peel", "peeled_garlic", true, false, "Slice"), CookGesture.Peel, 2f, "knife", "Scrape the loose skin off with the knife (2 strokes)"),
                Chop(R("peeled_garlic", "knife", "Mince", "minced_garlic", true, false, "Peel"), 6, 0.003f),
                // Cobek & ulekan
                R("sliced_shallot", "cobek", "Add to cobek", "cobek_shallot", true, true, "Fry"),
                R("peeled_garlic", "cobek_shallot", "Add to cobek", "cobek_bawang", true, true, "Fry"),
                R("minced_garlic", "cobek_shallot", "Add to cobek", "cobek_bawang", true, true, "Fry"),
                R("sliced_chili", "cobek_bawang", "Add to cobek", "cobek_bumbu", true, true, "Fry"),
                Fail(G(R("cobek_bumbu", "ulekan", "Grind (ulek)", "sambal", true, false, "Whisk", "Slice"), CookGesture.Grind, 2.5f, "ulekan", "Press the ulekan into the cobek and rub it around until it turns red")),
                // Scooping and plating with the centong
                G(R("cooked_rice", "centong", "Scoop", "centong_rice", false, true, "Stir", "Pour"), CookGesture.Scoop, 1f, "centong", "Dip the centong into the rice and lift it out"),
                Extra(G(R("centong_rice", "plate", "Plate", "nasi_plate", true, true, "Pour back"), CookGesture.Tilt, 1f, "centong_rice", "Turn the centong over the plate (a little shake helps) so the rice drops onto it"), "centong"),
            };
            return b;
        }

        public static RecipeBook SambalBook()
        {
            var b = ScriptableObject.CreateInstance<RecipeBook>();
            b.name = "Recipes_SambalUlek";
            var toast = G(R("terasi", "stove", "Toast (bakar)", "terasi_bakar", true, false, "Boil", "Slice"), CookGesture.Hold, 3f, "terasi", "Hold the terasi over the lit burner until the ring fills");
            toast.failOnGestureTimeout = false;
            b.recipes = new List<RecipeDefinition>
            {
                // Prep
                G(R("shallot", "knife", "Peel", "peeled_shallot", true, false, "Slice", "Grind"), CookGesture.Peel, 3f, "knife", "Scrape the knife along the shallot 3 times to peel off the skin"),
                G(R("garlic", "knife", "Smash (geprek)", "smashed_garlic", true, false, "Slice", "Peel"), CookGesture.Flick, 1f, "knife", "Slam the flat of the knife down on the garlic once"),
                G(R("smashed_garlic", "knife", "Peel", "peeled_garlic", true, false, "Slice"), CookGesture.Peel, 2f, "knife", "Scrape the loose skin off with the knife (2 strokes)"),
                Chop(R("chili", "knife", "Cut roughly", "chili_rough", true, false, "Peel", "Grind"), 3, 0.025f),
                Chop(R("tomato", "knife", "Cut", "tomato_cut", true, false, "Peel", "Grind"), 3, 0.015f),
                toast,
                // Into the cobek: aromatics first, then chili, then salt (salt helps the ulekan grip)
                R("peeled_shallot", "cobek", "Add to cobek", "cobek_s1", true, true, "Fry", "Pour"),
                R("peeled_garlic", "cobek_s1", "Add to cobek", "cobek_s2", true, true, "Fry", "Pour"),
                R("rawit", "cobek_s2", "Add to cobek", "cobek_s3", true, true, "Fry", "Slice"),
                R("chili_rough", "cobek_s3", "Add to cobek", "cobek_s4", true, true, "Fry"),
                G(R("salt", "cobek_s4", "Season", "cobek_s5", false, true, "Boil"), CookGesture.Flick, 3f, "salt", "Shake the salt over the cobek 3 times"),
                // First ulek: coarse
                Fail(G(R("cobek_s5", "ulekan", "Grind (ulek)", "sambal_kasar", true, false, "Whisk", "Slice", "Stir"), CookGesture.Grind, 2f, "ulekan", "Press the ulekan into the cobek and rub it around until it is a coarse paste")),
                // Tomato + toasted terasi, second ulek: smooth
                R("tomato_cut", "sambal_kasar", "Add to cobek", "cobek_s6", true, true, "Fry"),
                R("terasi_bakar", "cobek_s6", "Add to cobek", "cobek_s7", true, true, "Fry"),
                Fail(G(R("cobek_s7", "ulekan", "Grind (ulek)", "sambal_ulek", true, false, "Whisk", "Stir"), CookGesture.Grind, 2.5f, "ulekan", "Ulek again, pressing down, until the tomato is crushed and the sambal is smooth")),
            };
            return b;
        }

        public static MissionDefinition SambalUlek(RecipeBook book)
        {
            var m = ScriptableObject.CreateInstance<MissionDefinition>();
            m.name = "Mission_3_SambalUlek";
            m.menuIndex = 3;
            m.menuLabel = "Sambal Ulek";
            m.missionName = "Mission 3: Sambal Terasi Ulek";
            m.description = "Peel the bawang, cut the cabai and tomat, toast the terasi, then ulek everything in the cobek in two rounds: coarse first, then smooth.";
            m.difficulty = new MissionDifficulty { timeLimitSeconds = 480, showHints = true, decoyCount = -1, gestureAmountScale = 1f, mistakeTimePenalty = 10f };
            m.spawnableItemIds = new List<string> { "shallot", "garlic", "rawit", "chili", "tomato", "terasi", "salt", "knife", "board", "cobek", "ulekan", "stove" };
            m.recipeBooks = new List<RecipeBook> { book };
            m.failItemIds = new List<string> { Sludge, BurntPan };
            m.objectives = new List<ObjectiveDefinition>
            {
                O(ObjectiveType.CreateItem, "peeled_shallot", "Peel a Bawang Merah with the Pisau."),
                O(ObjectiveType.CreateItem, "peeled_garlic", "Geprek a Bawang Putih with the flat of the knife, then peel it."),
                O(ObjectiveType.CreateItem, "chili_rough", "Cut a Cabai Merah roughly on the Talenan (3 cuts).", "Fingers near the blade = mistake. Evenly sized pieces = higher score."),
                O(ObjectiveType.CreateItem, "cobek_s4", "Put the shallot, the garlic, the Cabai Rawit and the cut cabai into the Cobek, in that order."),
                O(ObjectiveType.CreateItem, "cobek_s5", "Shake Salt over the cobek 3 times."),
                O(ObjectiveType.CreateItem, "sambal_kasar", "Ulek: press the Ulekan down into the Cobek and rub it around until it is a coarse paste.", "The cobek is heavy stone and won't slide, so push down while you grind."),
                O(ObjectiveType.CreateItem, "terasi_bakar", "Light the stove and hold the Terasi over the flame to toast it."),
                O(ObjectiveType.CreateItem, "tomato_cut", "Cut a Tomat on the Talenan (3 cuts)."),
                O(ObjectiveType.CreateItem, "sambal_ulek", "Add the tomato, then the toasted terasi, and ulek again until smooth."),
            };
            return m;
        }

        public static MissionDefinition NasiSambal(RecipeBook book)
        {
            var m = ScriptableObject.CreateInstance<MissionDefinition>();
            m.name = "Mission_2_NasiSambal";
            m.menuIndex = 2;
            m.menuLabel = "Nasi & Sambal";
            m.missionName = "Mission 2: Nasi & Sambal Bawang";
            m.description = "Wash and cook rice, peel and slice bawang, ulek a sambal, then plate the rice with the centong. Cut size gives your score; fingers near the knife are mistakes.";
            m.difficulty = new MissionDifficulty { timeLimitSeconds = 600, showHints = true, decoyCount = -1, gestureAmountScale = 1f, mistakeTimePenalty = 10f };
            m.spawnableItemIds = new List<string> { "pot_rice", "glass", "water", "strainer", "stove", "shallot", "garlic", "chili", "knife", "board", "cobek", "ulekan", "centong", "plate" };
            m.recipeBooks = new List<RecipeBook> { book };
            m.failItemIds = new List<string> { Sludge, BurntPan, BurntRice };
            m.objectives = new List<ObjectiveDefinition>
            {
                O(ObjectiveType.CreateItem, "washed_rice", "Wash the rice: fill the rice pot with water (straight from the sink tap, or with a Gelas), swirl it over the Saringan, then tilt gently to drain.", "Tip the pot too far while draining and the rice falls out (a mistake)."),
                O(ObjectiveType.CreateItem, "cooked_rice", "Pour in fresh water and cook the rice on the stove. Take it off when the ring is GREEN."),
                O(ObjectiveType.CreateItem, "peeled_shallot", "Peel a Bawang Merah: touch it with the Pisau, choose 'Peel' and scrape."),
                O(ObjectiveType.CreateItem, "sliced_shallot", "Put it on the Talenan and slice it: 5 straight cuts, about 5 mm apart.", "Hold the food with curled fingertips (claw grip). Fingers near the blade = mistake. Even slices = higher score."),
                O(ObjectiveType.CreateItem, "peeled_garlic", "Geprek a Bawang Putih with the flat of the knife, then peel it."),
                O(ObjectiveType.CreateItem, "sliced_chili", "Slice a Cabai on the Talenan: 5 cuts, about 8 mm apart."),
                O(ObjectiveType.CreateItem, "sambal", "Put the shallot, then the garlic, then the chili in the Cobek and grind them with the Ulekan."),
                O(ObjectiveType.CreateItem, "nasi_plate", "Scoop rice with the Centong and put it on a Plate."),
            };
            return m;
        }

        static ObjectiveDefinition O(ObjectiveType t, string target, string text, string hint = null)
            => new ObjectiveDefinition { type = t, target = target, instruction = text, hint = hint, count = 1 };

        // ---------- Missions ----------
        public static MissionDefinition Tutorial(RecipeBook friedEgg)
        {
            var m = ScriptableObject.CreateInstance<MissionDefinition>();
            m.name = "Mission_0_Tutorial";
            m.menuIndex = 0;
            m.missionName = "Tutorial: Fried Egg";
            m.description = "Learn spawning, combining and cooking. Mess it up and the egg turns into sludge or burns: bin it and try again. Mistakes cost time.";
            m.difficulty = new MissionDifficulty { timeLimitSeconds = 300, showHints = true, decoyCount = 1, gestureAmountScale = 1f, mistakeTimePenalty = 5f };
            m.spawnableItemIds = new List<string> { "egg", "pan", "plate", "stove" };
            m.recipeBooks = new List<RecipeBook> { friedEgg };
            m.failItemIds = new List<string> { Sludge, BurntPan };
            m.objectives = new List<ObjectiveDefinition>
            {
                O(ObjectiveType.SpawnItem, "pan", "Turn your LEFT palm up to open the Spawn Menu, then touch 'Frying Pan'.", "Items appear on the counter after a moment."),
                O(ObjectiveType.SpawnItem, "egg", "Spawn an Egg."),
                O(ObjectiveType.CreateItem, "egg_in_pan", "Grab the Egg, touch it to the pan, choose 'Crack', then tap it down twice.", "Careful: a wrong choice turns the egg into sludge (a mistake). Bin it and try again."),
                O(ObjectiveType.CreateItem, "fried_egg_pan", "Put the pan on the burner, choose 'Fry', and take it off when the ring turns GREEN.", "Too early = undercooked, too late = overcooked, much too late = burnt. Each mistake costs time."),
                O(ObjectiveType.CreateItem, "fried_egg", "Spawn a Plate, touch the pan to it, choose 'Serve' and tilt the pan over the plate."),
            };
            return m;
        }

        public static MissionDefinition SeasonedOmelette(RecipeBook omelette)
        {
            var m = ScriptableObject.CreateInstance<MissionDefinition>();
            m.name = "Mission_1_SeasonedOmelette";
            m.menuIndex = 1;
            m.missionName = "Mission 1: Seasoned Omelette";
            m.description = "Crack, whisk, season, fry and serve.";
            m.difficulty = new MissionDifficulty { timeLimitSeconds = 180, showHints = false, decoyCount = -1, gestureAmountScale = 1f, mistakeTimePenalty = 10f };
            m.spawnableItemIds = new List<string> { "egg", "bowl", "whisk", "salt", "pan", "stove", "plate" };
            m.recipeBooks = new List<RecipeBook> { omelette };
            m.failItemIds = new List<string> { Sludge, BurntPan };
            m.objectives = new List<ObjectiveDefinition>
            {
                O(ObjectiveType.CreateItem, "cracked_egg", "Crack an egg into a bowl."),
                O(ObjectiveType.CreateItem, "beaten_egg", "Beat the egg."),
                O(ObjectiveType.CreateItem, "seasoned_egg", "Season it with salt."),
                O(ObjectiveType.CreateItem, "omelette_pan", "Cook it in a pan on the stove."),
                O(ObjectiveType.CreateItem, "omelette", "Serve it on a plate."),
            };
            return m;
        }

        // Juggling two dishes: rice in the pot on one burner while frying an egg on another. Tight timer.
        public static MissionDefinition RiceAndEggRush(RecipeBook friedEgg)
        {
            var ns = NasiSambal(IndonesianBook());
            var m = ScriptableObject.CreateInstance<MissionDefinition>();
            m.name = "Mission_4_RiceAndEggRush";
            m.menuIndex = 4;
            m.missionName = "Mission 4: Rice & Egg Rush";
            m.menuLabel = "Rice & Egg Rush";
            m.description = "Two burners, two dishes, one clock. Cook rice in the pot while you fry an egg, then plate both hot.";
            m.difficulty = new MissionDifficulty { timeLimitSeconds = 420, showHints = false, decoyCount = -1, gestureAmountScale = 1f, mistakeTimePenalty = 10f };
            m.recipeBooks = new List<RecipeBook> { friedEgg, IndonesianBook() };
            m.failItemIds = new List<string> { Sludge, BurntPan, BurntRice };
            var ids = new List<string>(ns.spawnableItemIds);
            foreach (var id in new[] { "egg", "pan", "plate", "stove", "salt", "pepper" }) if (!ids.Contains(id)) ids.Add(id);
            m.spawnableItemIds = ids;
            var rice = new List<ObjectiveDefinition>();
            foreach (var o in ns.objectives) { rice.Add(o); if (o.target == "cooked_rice") break; }
            var cooked = rice.Find(o => o.target == "cooked_rice");
            rice.Remove(cooked);
            m.objectives = new List<ObjectiveDefinition>(rice);
            m.objectives.Add(O(ObjectiveType.CreateItem, "egg_in_pan", "While the rice cooks: crack an egg into a pan on a SECOND burner."));
            if (cooked != null) m.objectives.Add(cooked);
            m.objectives.Add(O(ObjectiveType.CreateItem, "fried_egg_pan", "Fry the egg. Watch both burner timers on the HUD!"));
            m.objectives.Add(O(ObjectiveType.CreateItem, "fried_egg", "Serve the egg on a plate while it's hot."));
            var plate = ns.objectives.Find(o => o.target == "nasi_plate");
            if (plate != null) m.objectives.Add(plate);
            return m;
        }

        // Empty, locked slot. Fill in recipes/objectives and untick 'locked' to make it playable.
        public static MissionDefinition Placeholder(int index)
        {
            var m = ScriptableObject.CreateInstance<MissionDefinition>();
            m.name = $"Mission_{index}_Placeholder";
            m.menuIndex = index;
            m.locked = true;
            m.missionName = $"Mission {index}";
            m.description = "Placeholder. Add a recipe book, spawnable items and objectives, then untick 'locked'.";
            m.difficulty = new MissionDifficulty { timeLimitSeconds = 240, showHints = false, decoyCount = -1, gestureAmountScale = 1f, mistakeTimePenalty = 10f };
            m.failItemIds = new List<string> { Sludge, BurntPan };
            return m;
        }

        public static List<RecipeBook> RecipeBooks(out RecipeBook friedEgg, out RecipeBook omelette)
        {
            friedEgg = FriedEggBook();
            omelette = OmeletteBook();
            return new List<RecipeBook> { friedEgg, omelette };
        }

        // ---------- Real water: what a container becomes when it is filled ----------
        public class LiquidRule
        {
            public string container; public FluidPreset liquid; public float minFill; public string result; public string action;
            public LiquidRule(string c, FluidPreset l, float min, string r, string a = null) { container = c; liquid = l; minFill = min; result = r; action = a; }
        }

        static List<LiquidRule> s_Rules;
        // container id + liquid + how full (0..1) -> item it turns into (+ action reported to the mission, so objectives count it)
        public static List<LiquidRule> LiquidRules()
        {
            if (s_Rules != null) return s_Rules;
            s_Rules = new List<LiquidRule>
            {
                new LiquidRule("cup",         FluidPreset.Water, 0.45f, "water",       "Fill water"),
                new LiquidRule("glass",       FluidPreset.Water, 0.45f, "glass_water", "Fill water"),
                new LiquidRule("pot",         FluidPreset.Water, 0.35f, "pot_water",   "Fill water"),
                new LiquidRule("pot_rice",    FluidPreset.Water, 0.30f, "rice_wash",   "Pour water"),
                new LiquidRule("washed_rice", FluidPreset.Water, 0.30f, "rice_ready",  "Pour water"),
            };
            return s_Rules;
        }

        // Free play: every item and every recipe, no timer, no objectives, mistakes cost nothing
        public static MissionDefinition FreePlay()
        {
            var m = ScriptableObject.CreateInstance<MissionDefinition>();
            m.name = "FreePlay";
            m.menuIndex = -1;
            m.freePlay = true;
            m.menuLabel = "Free Play";
            m.missionName = "Free Play";
            m.description = "Cook anything with every tool and ingredient. No timer, no steps.";
            m.difficulty = new MissionDifficulty { timeLimitSeconds = 0, showHints = false, decoyCount = -1, gestureAmountScale = 1f, mistakeTimePenalty = 0f, forgiving = false };
            m.failItemIds = new List<string> { Sludge, BurntPan, BurntRice };
            RecipeBooks(out var friedEgg, out var omelette);
            m.recipeBooks = new List<RecipeBook> { friedEgg, omelette, IndonesianBook(), SambalBook(), NasiGorengBook() };
            // fill in Items order, without what failed food turns into
            foreach (var it in Items()) if (it.id != Sludge && it.id != BurntPan && it.id != BurntRice && !m.spawnableItemIds.Contains(it.id)) m.spawnableItemIds.Add(it.id);
            return m;
        }

        // Index = menu button (Mission_0 ... Mission_4)
        public static List<MissionDefinition> Missions()
        {
            RecipeBooks(out var friedEgg, out var omelette);
            var list = new List<MissionDefinition> { Tutorial(friedEgg), SeasonedOmelette(omelette), NasiSambal(IndonesianBook()), SambalUlek(SambalBook()) };
            list.Add(RiceAndEggRush(friedEgg));
            list.Add(NasiGoreng());
            for (int i = list.Count; i < MenuSlots; i++) list.Add(Placeholder(i));
            return list;
        }
    }
}
