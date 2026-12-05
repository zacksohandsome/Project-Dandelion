using System;
using System.Collections.Generic;
using System.Linq;
using Dandelion.Expedition;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

namespace Dandelion.Editor
{
    public abstract class CatalogIdDrawer : PropertyDrawer
    {
        protected void Draw<T>(Rect rect, SerializedProperty property, GUIContent label,
            IEnumerable<T> authored, Func<T, string> key) where T : Enum
        {
            var kinds = ((T[])Enum.GetValues(typeof(T))).Concat(authored ?? Array.Empty<T>()).Distinct().ToArray();
            int[] values = kinds.Select(kind => Convert.ToInt32(kind)).ToArray();
            StringTableCollection strings = LocalizationEditorSettings.GetStringTableCollection("Dandelion");
            var table = strings == null ? null : strings.GetTable(new LocaleIdentifier("zh-Hant")) as StringTable;
            GUIContent[] captions = kinds.Select(kind =>
                new GUIContent((table != null ? table.GetEntry(key(kind))?.Value : null) ?? kind.ToString())).ToArray();

            using var scope = new EditorGUI.PropertyScope(rect, label, property);
            EditorGUI.BeginChangeCheck();
            int id = EditorGUI.IntPopup(rect, scope.content, property.intValue, captions, values);
            if (EditorGUI.EndChangeCheck())
                property.intValue = id;
        }
    }

    [CustomPropertyDrawer(typeof(GearKind))]
    public sealed class GearIdDrawer : CatalogIdDrawer
    {
        public override void OnGUI(Rect rect, SerializedProperty property, GUIContent label) =>
            Draw(rect, property, label, ItemCatalog.Current != null ? ItemCatalog.Current.GearKinds : null,
                kind => $"gear.{kind}.name");
    }

    [CustomPropertyDrawer(typeof(CargoKind))]
    public sealed class CargoIdDrawer : CatalogIdDrawer
    {
        public override void OnGUI(Rect rect, SerializedProperty property, GUIContent label) =>
            Draw(rect, property, label, ItemCatalog.Current != null ? ItemCatalog.Current.CargoKinds : null,
                kind => $"cargo.{kind}.name");
    }

    [CustomPropertyDrawer(typeof(EnemyKind))]
    public sealed class EnemyIdDrawer : CatalogIdDrawer
    {
        public override void OnGUI(Rect rect, SerializedProperty property, GUIContent label) =>
            Draw(rect, property, label, ItemCatalog.Current != null && ItemCatalog.Current.Enemies != null
                ? ItemCatalog.Current.Enemies.Kinds : null, ExpeditionTurns.EnemyNameKey);
    }
}
