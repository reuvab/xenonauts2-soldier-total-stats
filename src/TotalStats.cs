using System;
using System.Collections.Generic;
using System.Linq;
using Artitas;
using TMPro;
using UnityEngine;
using Xenonauts.Strategy.Utils;

namespace SoldierTotalStats;

internal static class TotalStats
{
    // Not a value the game's SortField defines; lets the game's own comparer carry "sort by total"
    // so clicking the header twice flips the order exactly like the built-in columns.
    public const int TotalSortField = 1000;

    // Rounded per stat so the total matches the numbers shown in the row.
    public static int Compute(Entity actor) =>
        Mathf.RoundToInt(actor.UnmodifiedHitPoints().ToStrategyBoundedRange().Value)
        + Mathf.RoundToInt(actor.TimeUnits().ToStrategyBoundedRange().Value)
        + Mathf.RoundToInt(actor.Accuracy().ToStrategyBoundedRange().Value)
        + Mathf.RoundToInt(actor.Strength().ToStrategyBoundedRange().Value)
        + Mathf.RoundToInt(actor.Reflexes().ToStrategyBoundedRange().Value)
        + Mathf.RoundToInt(actor.Bravery().ToStrategyBoundedRange().Value);
}

// Colours every total from red (lowest in the list) to green (highest), separately per screen.
internal static class TotalColors
{
    private sealed class Screen
    {
        public readonly Dictionary<TMP_Text, int> Totals = new Dictionary<TMP_Text, int>();
        public bool Dirty;
    }

    private static readonly Color Low = new Color(0.85f, 0.2f, 0.2f);
    private static readonly Color Mid = new Color(0.95f, 0.85f, 0.3f);
    private static readonly Color High = new Color(0.45f, 0.85f, 0.3f);

    private static readonly Dictionary<string, Screen> Screens = new Dictionary<string, Screen>();
    private static bool _listening;

    private static Screen Get(string screen)
    {
        if (!Screens.TryGetValue(screen, out var found))
            Screens[screen] = found = new Screen();
        return found;
    }

    public static void Clear(string screen) => Get(screen).Totals.Clear();

    public static void Remove(string screen, TMP_Text text)
    {
        var found = Get(screen);
        if (found.Totals.Remove(text))
            MarkDirty(found);
    }

    public static void Set(string screen, TMP_Text text, int value)
    {
        var found = Get(screen);
        found.Totals[text] = value;
        MarkDirty(found);
    }

    // The game fills rows one at a time, before they are on screen, so the lowest and highest total
    // are only known once the whole list is up. The colouring therefore waits until just before drawing.
    private static void MarkDirty(Screen screen)
    {
        screen.Dirty = true;
        if (_listening)
            return;
        _listening = true;
        Canvas.willRenderCanvases += Recolor;
    }

    private static void Recolor()
    {
        try
        {
            bool waiting = false;
            foreach (var screen in Screens.Values)
            {
                if (screen.Dirty)
                    screen.Dirty = !Recolor(screen.Totals);
                waiting |= screen.Dirty;
            }
            if (waiting)
                return;
        }
        catch (Exception e)
        {
            ModLog.WarnOnce("colouring the totals", e);
        }
        _listening = false;
        Canvas.willRenderCanvases -= Recolor;
    }

    // Returns false while the list is not on screen yet.
    private static bool Recolor(Dictionary<TMP_Text, int> totals)
    {
        // Rows are pooled: a soldier who was fired or transferred leaves a hidden row behind,
        // which must not stretch the scale.
        var shown = totals.Where(e => e.Key != null && e.Key.gameObject.activeInHierarchy).ToList();
        if (shown.Count == 0)
            return totals.Count == 0;
        int min = shown.Min(e => e.Value), max = shown.Max(e => e.Value);
        foreach (var e in shown)
            e.Key.color = Interpolate(max > min ? (float)(e.Value - min) / (max - min) : 0.5f);
        return true;
    }

    private static Color Interpolate(float t) =>
        t < 0.5f ? Color.Lerp(Low, Mid, t * 2f) : Color.Lerp(Mid, High, (t - 0.5f) * 2f);
}
