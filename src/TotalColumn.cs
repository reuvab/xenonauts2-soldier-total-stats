using System;
using System.Linq;
using System.Reflection;
using Artitas;
using Common.UI.Unity;
using TMPro;
using UnityEngine;

namespace SoldierTotalStats;

// The TOT column itself. Every soldier list in the game (soldier picker, Manage, Recruit) is built
// the same way: a header row of sort toggles and pooled rows of stat cells, sorted through a
// comparer held by the screen. So one implementation serves all of them; SoldierList knows where
// each screen keeps those parts.
internal static class TotalColumn
{
    public const string HeaderName = "SoldierTotalStats_Header";
    public const string CellName = "SoldierTotalStats_Cell";
    // Looked up by name: the number behind it can change when the game adds columns.
    public const string BraveryKey = "Bravery";

    private const BindingFlags Public = BindingFlags.Instance | BindingFlags.Public;

    public static void AddHeader(SoldierList list, object screen)
    {
        try
        {
            var toggles = list.Columns(screen);
            var keyType = toggles?.GetType().GetGenericArguments()[0];
            var bravery = toggles == null ? null : toggles[Enum.Parse(keyType, BraveryKey)] as Component;
            if (bravery == null)
            {
                ModLog.Warn($"{list.Label}: Bravery header not found; columns present: "
                    + (toggles == null ? "none" : string.Join(", ", toggles.Keys.Cast<object>())));
                return;
            }

            var clone = UiClone.CloneAfter(bravery.transform, HeaderName);
            list.HeaderAdded = true;
            foreach (var text in clone.GetComponentsInChildren<TMP_Text>(true))
                text.text = "TOT";

            // The column is useful without these two, so neither may stop the other.
            Attempt($"{list.Label}: tooltip", () => UiClone.ReplaceTooltip(clone, "TOTAL",
                "Sum of Health + Time Units + Accuracy + Strength + Reflexes + Bravery."));
            Attempt($"{list.Label}: sort header", () =>
            {
                var toggle = WireToggle(list, screen, clone);
                // Registered after the game wired its own listeners, so the game only uses this entry
                // to reset the header highlight when the screen opens, as it does for its own columns.
                if (toggle != null)
                    toggles[Enum.ToObject(keyType, TotalStats.TotalSortField)] = toggle;
            });
        }
        catch (Exception e)
        {
            ModLog.Warn($"{list.Label}: header patch failed: {e}");
        }
    }

    private static GHIToggle WireToggle(SoldierList list, object screen, GameObject clone)
    {
        var toggle = clone.GetComponent<GHIToggle>();
        if (toggle == null)
        {
            ModLog.Warn($"{list.Label}: cloned header has no GHIToggle; sorting disabled");
            return null;
        }
        toggle.SetIsOnWithoutNotify(false);
        toggle.onValueChanged.RemoveAllListeners();
        toggle.onLeftClick.RemoveAllListeners();
        if (!Patches.SortingAvailable || !list.CanSort)
        {
            toggle.interactable = false;
            return null;
        }
        // Same behaviour as the game's own column handlers in OnCreate.
        toggle.onValueChanged.AddListener(isOn =>
        {
            try
            {
                if (isOn && list.AcceptsClicks(screen))
                    list.SortByTotal(screen);
            }
            catch (Exception e)
            {
                ModLog.WarnOnce($"{list.Label}: sort by total", e);
            }
        });
        return toggle;
    }

    public static void UpdateRow(SoldierList list, object row)
    {
        try
        {
            var braveryText = list.BraveryText(row);
            var reflexesText = list.ReflexesText(row);
            if (braveryText == null || reflexesText == null)
                return;
            var (braveryCell, reflexesCell) = UiClone.SiblingCells(braveryText.transform, reflexesText.transform);
            if (braveryCell == null || reflexesCell == null)
                throw new InvalidOperationException("could not locate the Bravery cell in the row");
            var cell = UiClone.CloneAfter(braveryCell, CellName);
            var text = cell.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault();
            if (text == null)
                return;
            // The clone still shows this soldier's Bravery; never leave that in place if a step below fails.
            text.text = string.Empty;
            DisableWrapping(text);

            var actor = list.Soldier(row);
            if (actor == null)
            {
                TotalColors.Remove(list.Label, text);
                return;
            }
            int total = TotalStats.Compute(actor);
            text.text = total.ToString("N0");
            TotalColors.Set(list.Label, text, total);
        }
        catch (Exception e)
        {
            ModLog.WarnOnce($"{list.Label}: row patch", e);
        }
    }

    // TextMeshPro replaced enableWordWrapping with textWrappingMode; which of them exists
    // depends on the game's Unity version. 0 is TextWrappingModes.NoWrap.
    private static void DisableWrapping(TMP_Text text)
    {
        var mode = typeof(TMP_Text).GetProperty("textWrappingMode", Public);
        if (mode != null)
            mode.SetValue(text, Enum.ToObject(mode.PropertyType, 0));
        else
            typeof(TMP_Text).GetProperty("enableWordWrapping", Public)?.SetValue(text, false);
    }

    private static void Attempt(string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            ModLog.WarnOnce(what, e);
        }
    }
}
