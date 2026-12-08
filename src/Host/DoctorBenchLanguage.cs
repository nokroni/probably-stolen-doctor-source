using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ProbablyStolenDoctor.Host
{
    [HarmonyPatch(typeof(OverlayHandler), nameof(OverlayHandler.ShowChooseItem), new[] {
        typeof(List<GameItem>), typeof(string), typeof(Action<GameItem>), typeof(Action),
        typeof(string), typeof(ButtonElement.Color), typeof(bool) })]
    internal static class DoctorBenchPickerLanguage
    {
        private static readonly FieldInfo Callback = typeof(MachineryButton).GetField("callback", BindingFlags.NonPublic | BindingFlags.Instance);
        [ThreadStatic] private static bool openingBenchPicker;

        internal static void Bind(MachineryButton choose)
        {
            if (!(Callback?.GetValue(choose) is Action showNativePicker)) return;
            choose.SetCallback(() =>
            {
                bool previous = openingBenchPicker;
                openingBenchPicker = true;
                try { showNativePicker(); }
                finally { openingBenchPicker = previous; }
            });
        }

        [HarmonyPrefix]
        internal static void Localize(ref string title, ref string no)
        {
            if (!openingBenchPicker) return;
            title = Texts.T("Choose recipe");
            no = Texts.T("Cancel");
        }
    }

    [HarmonyPatch(typeof(CraftingRecipe), nameof(CraftingRecipe.GetCraftingDetails))]
    internal static class DoctorBenchMaterialsLanguage
    {
        private static readonly ConditionalWeakTable<CraftingRecipe,object> BenchRecipes = new ConditionalWeakTable<CraftingRecipe,object>();
        [ThreadStatic] internal static bool RenderingRecipe;

        internal static void Bind(IEnumerable<CraftingRecipe> recipes)
        {
            foreach (var recipe in recipes) BenchRecipes.GetOrCreateValue(recipe);
        }

        [HarmonyPrefix]
        internal static void Begin(CraftingRecipe __instance,out bool __state)
        {
            __state = RenderingRecipe;
            RenderingRecipe = Texts.Locale != "en" && BenchRecipes.TryGetValue(__instance,out _);
        }

        [HarmonyFinalizer]
        internal static void End(bool __state) => RenderingRecipe = __state;
    }

    [HarmonyPatch(typeof(RichTextBuilder), nameof(RichTextBuilder.AddLine))]
    internal static class DoctorBenchIngredientHeading
    {
        [HarmonyPrefix]
        internal static void Localize(ref string __0)
        {
            if (DoctorBenchMaterialsLanguage.RenderingRecipe && __0 == "Required Materials:")
                __0 = Texts.T("Required Materials:");
        }
    }
}
