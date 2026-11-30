using System;
using UnityEngine;

namespace CookingMR
{
    // Knife = pisau (blade along local +Z, sharp edge pointing down -Y, flat sides facing +/-X)
    // Paddle = centong / rice paddle (head at the pivot, handle along +Z)
    // Bulb = bawang merah / putih, Log = lying cylinder (cabai, wortel, timun)
    public enum ItemShape { Sphere, Egg, Bowl, Pan, Plate, Stick, Cube, Board, Whisk, Shaker, Cup, Pot, Blob, Knife, Paddle, Bulb, Log, Slices }
    public enum FoodLook { None, FriedEgg, Omelette, Blob, Rice }
    public enum FluidPreset { None, RawEgg, BeatenEgg, Water, Oil, Custom }

    // Liquid inside a container item (bowl, pan, cup, pot). Made of small physics droplets that collide,
    // stick together (egg) or splash (water), and pour out when the container is tipped.
    [Serializable]
    public class FluidSettings
    {
        public FluidPreset preset = FluidPreset.None;
        [Tooltip("Custom only (presets set their own)")] public Color color = new Color(0.4f, 0.6f, 1f);
        [Tooltip("Yolk colour (Raw Egg)")] public Color yolkColor = new Color(1f, 0.65f, 0.1f);
        [Range(4, 60)] public int droplets = 26;
        [Tooltip("Droplet radius in meters")] public float dropletRadius = 0.0075f;
        [Range(0, 1)] public float viscosity = 0.5f;
        [Range(0, 1)] public float cohesion = 0.5f;
        public bool yolk;
        [Tooltip("When most of the liquid is spilled outside a pour, the item turns into this (e.g. 'bowl') and it counts as a mistake. Empty = no spill check")]
        public string emptyContainerId;
        [Range(0.2f, 1f)] public float spillFraction = 0.6f;
        [Tooltip("Water / oil / beaten egg: how full the container starts (0..1 of its inside volume)")]
        [Range(0f, 1f)] public float startFill = 0.55f;

        public bool Enabled => preset != FluidPreset.None;

        public FluidSettings Resolved()
        {
            var f = (FluidSettings)MemberwiseClone();
            switch (preset)
            {
                case FluidPreset.RawEgg: f.color = new Color(0.97f, 0.95f, 0.85f); f.viscosity = 0.75f; f.cohesion = 0.8f; f.yolk = true; break;
                case FluidPreset.BeatenEgg: f.color = new Color(0.98f, 0.78f, 0.25f); f.viscosity = 0.55f; f.cohesion = 0.45f; f.yolk = false; break;
                case FluidPreset.Water: f.color = new Color(0.55f, 0.75f, 1f); f.viscosity = 0.05f; f.cohesion = 0.05f; f.yolk = false; break;
                case FluidPreset.Oil: f.color = new Color(0.95f, 0.8f, 0.3f); f.viscosity = 0.35f; f.cohesion = 0.15f; f.yolk = false; break;
            }
            return f;
        }
    }

    // One spawnable / producible thing (tool, ingredient or intermediate dish).
    [CreateAssetMenu(menuName = "Cooking MR/Item Definition", fileName = "Item_")]
    public class ItemDefinition : ScriptableObject
    {
        [Tooltip("Unique id used by recipes and objectives, e.g. 'egg', 'cracked_egg'")]
        public string id;
        public string displayName;

        [Tooltip("Optional. A COMPLETE prefab (already grabbable, with its own colliders). Replaces everything below.")]
        public GameObject prefab;

        [Header("Look")]
        [Tooltip("Optional. Your 3D model (visual only, no scripts needed). Replaces the code-made placeholder; grabbing, colliders and liquid still follow Shape + Size. Pivot = centre of the model, 1 unit = 1 m.")]
        public GameObject model;
        [Tooltip("Placeholder model made in code, and the collider/liquid volume shape")]
        public ItemShape shape = ItemShape.Sphere;
        public Color color = Color.white;
        [Tooltip("Handle / cap / second part colour")]
        public Color secondaryColor = new Color(0.25f, 0.17f, 0.1f);
        [Range(0, 1)] public float smoothness = 0.4f;
        [Range(0, 1)] public float metallic = 0f;
        [Tooltip("Size in meters (X = width/diameter, Y = height, Z = depth)")]
        public Vector3 size = new Vector3(0.06f, 0.06f, 0.06f);

        [Header("Weight & inertia")]
        [Tooltip("Mass in kg. 0 = automatic from shape and size (e.g. stone cobek ~2.5 kg, knife ~0.18 kg). Liquid inside adds its own weight")]
        public float massKg = 0f;
        [Tooltip("How hard it is to spin / tip over. 1 = normal physics, higher = steadier. 0 = automatic (containers and boards are steadier, round food rolls less)")]
        public float inertiaScale = 0f;
        [Tooltip("Keeps the centre of mass low so bowls, pots and cobek don't tip over easily. Off = centre of the colliders")]
        public bool lowCenterOfMass = true;

        [Header("Contents")]
        [Tooltip("Cooked food shown inside the pan / on the plate. For sliceable food (chopping) this is also the colour of the cut faces (the inside)")]
        public FoodLook food = FoodLook.None;
        public Color foodColor = Color.white;
        public Color foodSecondaryColor = new Color(1f, 0.65f, 0.1f);
        [Tooltip("Liquid inside this item (egg, water...)")]
        public FluidSettings fluid = new FluidSettings();
    }
}
