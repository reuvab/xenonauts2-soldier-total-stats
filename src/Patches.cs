using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Artitas;
using Common;
using Common.Content;
using Common.Utilities.Comparers;
using HarmonyLib;

namespace SoldierTotalStats;

// Nothing here carries [HarmonyPatch], so the game's own PatchAll call on the mod finds nothing to do:
// it runs while the game is still starting, and one missing target would make it drop every patch.
// SoldierTotalStatsLifecycle calls Install instead, once a campaign's world is being created.
internal static class Patches
{
    private const string ComparerName = "Xenonauts.Common.Util.Comparers.StrategyActorComparer";

    private static readonly HashSet<MethodBase> Patched = new HashSet<MethodBase>();
    private static SoldierList[] _active = Array.Empty<SoldierList>();
    private static FieldInfo _sortField, _sortOrder;

    public static bool SortingAvailable { get; private set; }

    // Patching compiles the soldier screens, which since game 8.x reads the game's colour palette. If
    // that file is not loaded yet the read fails, and .NET never retries it: the game's own soldier
    // screens would stay broken until a restart. So never patch without it.
    private static bool PaletteLoaded() =>
        AssetReference.ContentManager.IsLoaded(Constants.Assets.MASTER_COLOR_PALETTE.Descriptor);

    // Returns false when it is too early; nothing has been touched then and it can be called again.
    public static bool Install(Harmony harmony)
    {
        if (!PaletteLoaded())
        {
            ModLog.Warn("the game's colour palette is not loaded; no TOT column for now");
            return false;
        }
        Patched.Clear();
        SortingAvailable = Try("sorting by total", () => InstallSorting(harmony));
        _active = SoldierList.All.Where(list => Try(list.Label, () => InstallList(harmony, list))).ToArray();
        return true;
    }

    private static bool Try(string what, Func<bool> install)
    {
        try
        {
            if (!install())
                return false;
            ModLog.Info($"{what}: ready");
            return true;
        }
        catch (Exception e)
        {
            ModLog.Warn($"{what}: not available: {e}");
            return false;
        }
    }

    private static bool InstallList(Harmony harmony, SoldierList list)
    {
        var missing = list.Resolve();
        if (missing.Count > 0)
        {
            ModLog.Warn($"{list.Label}: no TOT column, this game version has no {string.Join(", ", missing)}");
            foreach (var line in list.Describe())
                ModLog.Warn("  " + line);
            return false;
        }
        if (!list.CanSort)
            ModLog.Warn($"{list.Label}: the TOT column cannot be sorted in this game version");

        // The row patch goes first: without it there must be no header either.
        Patch(harmony, list.OnSetTarget, postfix: nameof(RowPostfix));
        Patch(harmony, list.OnCreate, postfix: nameof(CreatePostfix));
        if (list.OnEnter != null)
            Patch(harmony, list.OnEnter, prefix: nameof(EnterPrefix));
        return true;
    }

    private static bool InstallSorting(Harmony harmony)
    {
        var type = SoldierList.FindType(ComparerName);
        var compare = type == null ? null : SoldierList.FindMethod(type, "Compare", 2);
        _sortField = type == null ? null : AccessTools.Field(type, "sortField");
        _sortOrder = type == null ? null : AccessTools.Field(type, "sortOrder");
        if (compare == null || _sortField == null || _sortOrder == null || !_sortField.FieldType.IsEnum
            || compare.GetParameters().Any(p => p.ParameterType != typeof(Entity)))
        {
            ModLog.Warn("sorting by total: the game's soldier comparer has changed; the TOT column will not be sortable");
            return false;
        }
        Patch(harmony, compare, prefix: nameof(ComparePrefix));
        return true;
    }

    // Two lists can share an inherited method; patching it once is enough.
    private static void Patch(Harmony harmony, MethodInfo target, string prefix = null, string postfix = null)
    {
        if (!Patched.Add(target))
            return;
        harmony.Patch(target, Own(prefix), Own(postfix));
    }

    private static HarmonyMethod Own(string name) =>
        name == null ? null : new HarmonyMethod(AccessTools.Method(typeof(Patches), name));

    private static SoldierList ListOfElement(object element) =>
        Array.Find(_active, list => list.Element.IsInstanceOfType(element));

    private static SoldierList ListOfRow(object row) =>
        Array.Find(_active, list => list.Row.IsInstanceOfType(row));

    private static void CreatePostfix(object __instance)
    {
        var list = ListOfElement(__instance);
        if (list != null)
            TotalColumn.AddHeader(list, __instance);
    }

    // Colours are relative to the soldiers listed on that screen, so they reset when it opens.
    private static void EnterPrefix(object __instance)
    {
        var list = ListOfElement(__instance);
        if (list != null)
            TotalColors.Clear(list.Label);
    }

    private static void RowPostfix(object __instance)
    {
        var list = ListOfRow(__instance);
        if (list != null && list.HeaderAdded)
            TotalColumn.UpdateRow(list, __instance);
    }

    // Only takes over for comparers whose sort field was set by our header, so sorting by any of
    // the game's own columns is unaffected.
    private static bool ComparePrefix(object __instance, Entity __0, Entity __1, ref int __result)
    {
        try
        {
            if (Convert.ToInt32(_sortField.GetValue(__instance)) != TotalStats.TotalSortField)
                return true;
            __result = CompareTotals(__0, __1, (int)_sortOrder.GetValue(__instance));
            return false;
        }
        catch (Exception e)
        {
            ModLog.WarnOnce("sorting by total", e);
            return true;
        }
    }

    private static int CompareTotals(Entity x, Entity y, int order)
    {
        if (Equals(x, y))
            return 0;
        if (x == null)
            return 1;
        if (y == null)
            return -1;
        int result = order * TotalStats.Compute(x).CompareTo(TotalStats.Compute(y));
        return result != 0 ? result : EntityNameComparer.Default.Compare(x, y);
    }
}
