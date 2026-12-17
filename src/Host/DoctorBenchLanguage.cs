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
        private sealed class OutputEstimate
        {
            internal int Yield,UnitsPerBatch;
            internal Func<GameItem,bool>[] Checks;
        }
        private static readonly ConditionalWeakTable<CraftingRecipe,OutputEstimate> Estimates=new();
        internal static void Estimate(CraftingRecipe recipe,int output,params Func<GameItem,bool>[] inputs)
            => Estimates.Add(recipe,new OutputEstimate{Yield=output,UnitsPerBatch=1,Checks=inputs});
        internal static void EstimatePairs(CraftingRecipe recipe,int output,Func<GameItem,bool> material)
            => Estimates.Add(recipe,new OutputEstimate{Yield=output,UnitsPerBatch=2,Checks=new[]{material}});

        // Price and purity callbacks can create real lots. Never invoke a crafting callback to preview.
        internal static int Possible(CraftingRecipe recipe,List<GameItem> stock)
        {
            if (stock==null || stock.Count==0 || !Estimates.TryGetValue(recipe,out var estimate)) return -1;
            var seen=new HashSet<GameItem>();
            var counts=new int[estimate.Checks.Length];
            foreach(var item in stock)
            {
                if (item==null || item.unitCount<=0 || !seen.Add(item)) continue;
                for(int i=0;i<counts.Length;i++)
                {
                    if (!estimate.Checks[i](item)) continue;
                    counts[i]+=item.unitCount;
                    break; // Each recipe uses disjoint ingredient classes.
                }
            }
            int batches=counts[0];
            for(int i=1;i<counts.Length;i++) batches=Math.Min(batches,counts[i]);
            return batches/estimate.UnitsPerBatch*estimate.Yield;
        }
        [HarmonyPostfix]
        internal static void ShowOutput(CraftingRecipe __instance,List<GameItem> __0,RichTextBuilder __result)
        {
            int units=Possible(__instance,__0);
            if (__result!=null && units>=0) __result.AddLine(string.Format(Texts.T("Inputs ready · up to {0} units now"),units));
        }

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
