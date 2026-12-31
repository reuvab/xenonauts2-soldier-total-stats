using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Artitas;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace SoldierTotalStats;

// One of the game's soldier lists, described by name and looked up at runtime. Nothing here refers
// to the game's soldier screens at compile time, so a game update that renames or moves something
// disables at most one list (with a log line saying what is missing) instead of the whole mod.
internal sealed class SoldierList
{
    private const BindingFlags Declared =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    public static readonly SoldierList[] All =
    {
        new SoldierList("soldier picker", "Xenonauts.Strategy.UI.SoldierSelectionElement",
            "Xenonauts.Strategy.UI.SoldierSelectionRowController", "_controllers"),
        new SoldierList("manage soldiers", "Strategy.UI.Elements.Soldiers.SoldiersManageElement",
            "Xenonauts.Strategy.UI.SoldierInfoRowController", "_soldierControllers"),
        new SoldierList("recruit soldiers", "Strategy.UI.Elements.Soldiers.SoldiersRecruitElement",
            "Xenonauts.Strategy.UI.SoldierRecruitmentRowController", "_soldierControllers"),
    };

    public readonly string Label;
    private readonly string _elementName, _rowName, _rowsFieldName;

    public Type Element { get; private set; }
    public Type Row { get; private set; }
    public MethodInfo OnCreate { get; private set; }
    public MethodInfo OnEnter { get; private set; }
    public MethodInfo OnSetTarget { get; private set; }

    private FieldInfo _columns, _comparer, _rows, _gate, _braveryText, _reflexesText;
    private PropertyInfo _target;

    // Set once the header exists; rows get a TOT cell only then, so a list never ends up misaligned.
    public bool HeaderAdded;

    private SoldierList(string label, string elementName, string rowName, string rowsFieldName)
    {
        Label = label;
        _elementName = elementName;
        _rowName = rowName;
        _rowsFieldName = rowsFieldName;
    }

    // Looks everything up. Returns what is missing; an empty list means the column can be added.
    public List<string> Resolve()
    {
        HeaderAdded = false;
        var missing = new List<string>();
        Element = FindType(_elementName);
        Row = FindType(_rowName);
        if (Element == null)
            missing.Add($"class {_elementName}");
        if (Row == null)
            missing.Add($"class {_rowName}");
        if (missing.Count > 0)
            return missing;

        OnCreate = FindMethod(Element, "OnCreate", 0);
        OnEnter = FindMethod(Element, "OnEnter", 1);
        OnSetTarget = FindMethod(Row, "OnSetTarget", 0);
        _columns = FindField(Element, "columnToggles", IsColumnDictionary);
        _comparer = FindField(Element, "_comparer", t => SetSortColumn(t) != null);
        _rows = FindField(Element, _rowsFieldName, t => SortMethod(t) != null && t.IsGenericType
            && t.GetGenericArguments().Any(HoldsRow));
        _gate = FindField(Element, "_columnsChangeComparer", t => t == typeof(bool), byName: true);
        _braveryText = FindField(Row, "braveryText", IsText, byName: true);
        _reflexesText = FindField(Row, "reflexesText", IsText, byName: true);
        _target = Hierarchy(Row).Select(t => t.GetProperty("Target", Declared)).FirstOrDefault(p => p != null);

        if (OnCreate == null) missing.Add($"{Element.Name}.OnCreate()");
        if (_columns == null) missing.Add($"{Element.Name}.columnToggles");
        if (OnSetTarget == null) missing.Add($"{Row.Name}.OnSetTarget()");
        if (_braveryText == null) missing.Add($"{Row.Name}.braveryText");
        if (_reflexesText == null) missing.Add($"{Row.Name}.reflexesText");
        if (_target == null) missing.Add($"{Row.Name}.Target");
        return missing;
    }

    // Since game 8.x the picker keeps its rows as a base class shared with the pilot picker.
    private bool HoldsRow(Type type) => type != typeof(object) && type.IsAssignableFrom(Row);

    public bool CanSort => _comparer != null && _rows != null;

    public IDictionary Columns(object element) => _columns.GetValue(element) as IDictionary;

    public TMP_Text BraveryText(object row) => _braveryText.GetValue(row) as TMP_Text;

    public TMP_Text ReflexesText(object row) => _reflexesText.GetValue(row) as TMP_Text;

    // The row's target is the soldier itself, or a tuple that holds the soldier.
    public Entity Soldier(object row)
    {
        var target = _target.GetValue(row);
        if (target == null || target is Entity)
            return target as Entity;
        foreach (var type in Hierarchy(target.GetType()))
        {
            foreach (var field in type.GetFields(Declared))
            {
                if (field.FieldType == typeof(Entity))
                    return field.GetValue(target) as Entity;
            }
            foreach (var property in type.GetProperties(Declared))
            {
                if (property.PropertyType == typeof(Entity) && property.GetIndexParameters().Length == 0)
                    return property.GetValue(target) as Entity;
            }
        }
        throw new MissingMemberException($"no soldier found in {target.GetType()}");
    }

    // False while the game itself is resetting the header toggles.
    public bool AcceptsClicks(object element) => _gate == null || (bool)_gate.GetValue(element);

    public void SortByTotal(object element)
    {
        var comparer = _comparer.GetValue(element);
        var method = SetSortColumn(comparer.GetType());
        var key = Enum.ToObject(method.GetParameters()[0].ParameterType, TotalStats.TotalSortField);
        method.Invoke(comparer, new[] { key });
        var rows = _rows.GetValue(element);
        SortMethod(rows.GetType()).Invoke(rows, null);
    }

    // What the class looks like in this game version, for the log when something is missing.
    public IEnumerable<string> Describe()
    {
        foreach (var type in new[] { Element, Row })
        {
            if (type == null)
                continue;
            yield return $"{type.FullName} : {type.BaseType}";
            yield return "  fields: " + string.Join(", ", type.GetFields(Declared).Select(f => $"{f.FieldType.Name} {f.Name}"));
            yield return "  properties: " + string.Join(", ", type.GetProperties(Declared).Select(p => $"{p.PropertyType.Name} {p.Name}"));
            yield return "  methods: " + string.Join(", ", type.GetMethods(Declared).Select(m => $"{m.Name}/{m.GetParameters().Length}"));
        }
    }

    // By full name, or by class name alone in case the class only moved to another namespace.
    public static Type FindType(string fullName)
    {
        var assemblies = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a.GetName().Name.StartsWith("Assembly-CSharp", StringComparison.Ordinal)).ToArray();
        var exact = assemblies.Select(a => a.GetType(fullName, false)).FirstOrDefault(t => t != null);
        if (exact != null)
            return exact;
        var name = fullName.Substring(fullName.LastIndexOf('.') + 1);
        var moved = assemblies.SelectMany(AccessTools.GetTypesFromAssembly)
            .Where(t => t.Name == name && !t.IsNested).ToArray();
        return moved.Length == 1 ? moved[0] : null;
    }

    // Harmony cannot reliably patch methods of generic classes, so those do not count as found.
    public static MethodInfo FindMethod(Type type, string name, int parameters) =>
        Hierarchy(type).Where(t => !t.IsGenericType).SelectMany(t => t.GetMethods(Declared))
            .FirstOrDefault(m => m.Name == name && m.GetParameters().Length == parameters
                && !m.IsAbstract && !m.IsGenericMethod);

    // The field with the known name if it still has a usable type. Otherwise the only field that
    // fits by type, or (byName) by type and by a name that differs only in case or underscores.
    private static FieldInfo FindField(Type type, string name, Func<Type, bool> fits, bool byName = false)
    {
        var fields = Hierarchy(type).SelectMany(t => t.GetFields(Declared)).Where(f => fits(f.FieldType)).ToArray();
        var exact = fields.FirstOrDefault(f => f.Name == name);
        if (exact != null)
            return exact;
        if (byName)
            fields = fields.Where(f => string.Equals(f.Name.Trim('_'), name.Trim('_'), StringComparison.OrdinalIgnoreCase)).ToArray();
        return fields.Length == 1 ? fields[0] : null;
    }

    private static IEnumerable<Type> Hierarchy(Type type)
    {
        for (var t = type; t != null && t != typeof(object); t = t.BaseType)
            yield return t;
    }

    private static bool IsText(Type type) => typeof(TMP_Text).IsAssignableFrom(type);

    private static bool IsColumnDictionary(Type type)
    {
        if (!type.IsGenericType || !typeof(IDictionary).IsAssignableFrom(type))
            return false;
        var args = type.GetGenericArguments();
        return args.Length == 2 && args[0].IsEnum && Enum.IsDefined(args[0], TotalColumn.BraveryKey)
            && typeof(Component).IsAssignableFrom(args[1]);
    }

    private static MethodInfo SetSortColumn(Type type)
    {
        var method = FindInherited(type, "SetSelectedSortColumn", 1);
        return method != null && method.GetParameters()[0].ParameterType.IsEnum ? method : null;
    }

    private static MethodInfo SortMethod(Type type) => FindInherited(type, "Sort", 0);

    private static MethodInfo FindInherited(Type type, string name, int parameters) =>
        Hierarchy(type).SelectMany(t => t.GetMethods(Declared))
            .FirstOrDefault(m => m.Name == name && m.GetParameters().Length == parameters && !m.IsGenericMethod);
}
