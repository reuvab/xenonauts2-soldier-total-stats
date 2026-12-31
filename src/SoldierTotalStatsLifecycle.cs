using System;
using System.Collections.Generic;
using Artitas;
using Common.Content;
using Common.Content.DataStructures;
using Common.Content.Lifecycle;
using HarmonyLib;
using UnityEngine;

namespace SoldierTotalStats;

// Writes to Unity's Player.log (the game's log4net config only records errors) and to
// SoldierTotalStats.log in the game's user data folder, which is written at once rather than buffered.
public static class ModLog
{
    public const string Prefix = "[SoldierTotalStats]";

    // Keep in step with mod/manifest.json.
    private const string ModVersion = "1.0.2";

    private static readonly HashSet<string> Warned = new HashSet<string>();
    private static string _file;

    public static void Info(string message)
    {
        Debug.Log($"{Prefix} {message}");
        Append(message);
    }

    public static void Warn(string message)
    {
        Debug.LogWarning($"{Prefix} {message}");
        Append("WARN " + message);
    }

    // For code that runs for every row or comparison: one line per place, not one per call.
    public static void WarnOnce(string what, Exception e)
    {
        if (Warned.Add(what))
            Warn($"{what} failed (logged once): {e}");
    }

    public static void WriteVersions()
    {
        try
        {
            Info($"mod {ModVersion}, game {Application.version}, Unity {Application.unityVersion}");
        }
        catch (Exception)
        {
            // only informative
        }
    }

    private static void Append(string message)
    {
        try
        {
            _file ??= System.IO.Path.Combine(Application.persistentDataPath, "SoldierTotalStats.log");
            System.IO.File.AppendAllText(_file, $"{System.DateTime.Now:yyyy-MM-dd HH:mm:ss} {Prefix} {message}\n");
        }
        catch (System.Exception)
        {
            // logging must never break the game
        }
    }
}

// Called by the game. The patches wait for the first campaign: by then the game has loaded what the
// soldier screens need, and it has not built those screens yet.
public class SoldierTotalStatsLifecycle : IContentPackLifecycle
{
    private Harmony _harmony;
    private bool _installed;

    public void Create(ContentPackState pack, Harmony patcher)
    {
        _harmony = patcher;
        _installed = false;
        ModLog.WriteVersions();
        ModLog.Info("Create - mod loaded, waiting for a campaign");
    }

    public void Destroy() => ModLog.Info("Destroy - mod unloaded");

    public void OnWorldCreate(IContentPackLifecycle.Section section, WeakReference<World> world)
    {
        if (_installed || section != IContentPackLifecycle.Section.Strategy)
            return;
        try
        {
            _installed = Patches.Install(_harmony);
        }
        catch (Exception e)
        {
            ModLog.Warn($"could not install: {e}");
        }
    }

    public void OnWorldDispose(IContentPackLifecycle.Section section, WeakReference<World> world) { }

    public IEnumerable<Descriptor> GetRequiredAssets(IContentPackLifecycle.Section section) =>
        Array.Empty<Descriptor>();
}
