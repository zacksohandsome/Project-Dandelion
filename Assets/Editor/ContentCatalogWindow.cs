using System;
using Dandelion.Expedition;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

namespace Dandelion.Editor
{
    public sealed class ContentCatalogWindow : EditorWindow
    {
        private enum Category { Gear, Cargo, Enemies, Samples }

        private static readonly string[] Categories = { "裝備", "道具與素材", "敵人", "試用品" };
        private static readonly string[] Arrays = { "gear", "cargo", "enemies", "formulas" };
        private static readonly string[] GearFilters = { "全部", "武器", "盔甲", "飾品" };
        private static readonly string[] CargoTypes = { "消耗道具", "素材" };
        private static readonly string[][] Columns =
        {
            new[] { "balance.attack", "balance.defense", "balance.health", "recipe.parts" },
            new[] { "stackLimit", "shopPrice", "resalePrice", "throwRange" },
            new[] { "health", "defense", "evasion", "strikeDamage" },
            Array.Empty<string>()
        };
        private static readonly string[][] Headings =
        {
            new[] { "攻擊", "防禦", "生命", "零件" },
            new[] { "堆疊", "購買", "出售", "投擲" },
            new[] { "生命", "防禦", "迴避", "普攻" },
            Array.Empty<string>()
        };

        private Category category;
        private GearSlot newSlot;
        private int gearFilter;
        private int newCargoType;
        private int selected = -1;
        private Vector2 listScroll;
        private Vector2 detailScroll;
        private string search = "";
        private string newName = "";

        [MenuItem("Dandelion/Content Catalog")]
        private static void Open()
        {
            var window = GetWindow<ContentCatalogWindow>("內容總表");
            window.minSize = new Vector2(720, 360);
        }

        // 直接操作遊戲目錄的序列化欄位。調整會進入 Unity Undo，遊戲讀取同一份資料。
        private void OnGUI()
        {
            ItemCatalog catalog = ItemCatalog.Current;
            if (catalog == null || catalog.Enemies == null)
            {
                EditorGUILayout.HelpBox("找不到出勤道具目錄或敵人設定。", MessageType.Error);
                return;
            }

            EditorGUI.BeginChangeCheck();
            category = (Category)GUILayout.Toolbar((int)category, Categories);
            if (EditorGUI.EndChangeCheck())
            {
                selected = -1;
                listScroll = Vector2.zero;
            }

            StringTableCollection strings = LocalizationEditorSettings.GetStringTableCollection("Dandelion");
            if (DrawToolbar(catalog, strings))
                return;

            var data = new SerializedObject(category == Category.Enemies ? (UnityEngine.Object)catalog.Enemies : catalog);
            SerializedProperty entries = data.FindProperty(Arrays[(int)category]);
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawList(entries, strings);
                DrawDetails(entries, strings, catalog);
            }
            data.ApplyModifiedProperties();
        }

        private bool DrawToolbar(ItemCatalog catalog, StringTableCollection strings)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                search = EditorGUILayout.TextField("搜尋", search);
                if (category == Category.Gear)
                    gearFilter = EditorGUILayout.Popup(gearFilter, GearFilters, GUILayout.Width(80));
            }

            if (category == Category.Samples)
                return false;

            using (new EditorGUILayout.HorizontalScope())
            {
                newName = EditorGUILayout.TextField("新品項名稱", newName);
                if (category == Category.Gear)
                    newSlot = (GearSlot)EditorGUILayout.EnumPopup(newSlot, GUILayout.Width(100));
                if (category == Category.Cargo)
                    newCargoType = EditorGUILayout.Popup(newCargoType, CargoTypes, GUILayout.Width(100));
                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(newName) || strings == null))
                {
                    if (!GUILayout.Button("新增", GUILayout.Width(58)))
                        return false;
                }
            }

            CreateEntry(catalog, strings);
            return true;
        }

        private void CreateEntry(ItemCatalog catalog, StringTableCollection strings)
        {
            Undo.RecordObject(catalog, "新增內容");
            int id = catalog.ReserveContentId();
            UnityEngine.Object changed = catalog;
            switch (category)
            {
                case Category.Gear: catalog.AddGearDefinition(id, newSlot); break;
                case Category.Cargo: catalog.AddCargoDefinition(id, newCargoType == 0); break;
                case Category.Enemies:
                    changed = catalog.Enemies;
                    Undo.RecordObject(changed, "新增敵人");
                    catalog.Enemies.AddEnemyDefinition(id);
                    break;
            }
            SetText(strings, "zh-Hant", NameKey(category, id), newName.Trim());
            EditorUtility.SetDirty(catalog);
            EditorUtility.SetDirty(changed);
            selected = id;
            gearFilter = 0;
            newName = search = "";
            listScroll = new Vector2(0, float.MaxValue);
            detailScroll = Vector2.zero;
        }

        private void DrawList(SerializedProperty entries, StringTableCollection strings)
        {
            string[] columns = Columns[(int)category];
            using var panel = new EditorGUILayout.VerticalScope(GUILayout.Width(Mathf.Max(350, position.width * .52f)));
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("品項", EditorStyles.boldLabel, GUILayout.MinWidth(128));
                foreach (string heading in Headings[(int)category])
                    GUILayout.Label(heading, GUILayout.Width(48));
                GUILayout.Space(18);
            }

            listScroll = EditorGUILayout.BeginScrollView(listScroll);
            for (int index = 0; index < entries.arraySize; index++)
            {
                SerializedProperty entry = entries.GetArrayElementAtIndex(index);
                int id = entry.FindPropertyRelative("kind").intValue;
                string key = NameKey(category, id);
                string label = ReadText(strings, "zh-Hant", key);
                if (string.IsNullOrEmpty(label))
                    label = key;
                if (!Matches(entry, id, label, key))
                    continue;

                using var row = new EditorGUILayout.HorizontalScope();
                if (GUILayout.Toggle(id == selected, label, EditorStyles.miniButton, GUILayout.MinWidth(128)) && id != selected)
                {
                    selected = id;
                    detailScroll = Vector2.zero;
                }
                foreach (string column in columns)
                    EditorGUILayout.PropertyField(entry.FindPropertyRelative(column), GUIContent.none, GUILayout.Width(48));
            }
            EditorGUILayout.EndScrollView();
        }

        private bool Matches(SerializedProperty entry, int id, string label, string key)
        {
            if (category == Category.Gear && gearFilter != 0)
            {
                var kind = (GearKind)id;
                GearSlot slot = ItemCatalog.IsAuthored(id)
                    ? (GearSlot)entry.FindPropertyRelative("slot").enumValueIndex : new Gear { kind = kind }.Slot;
                if ((int)slot != gearFilter - 1)
                    return false;
            }
            return label.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                key.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void DrawDetails(SerializedProperty entries, StringTableCollection strings, ItemCatalog catalog)
        {
            using var panel = new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true));
            detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
            for (int index = 0; index < entries.arraySize; index++)
            {
                SerializedProperty entry = entries.GetArrayElementAtIndex(index);
                int id = entry.FindPropertyRelative("kind").intValue;
                if (id != selected)
                    continue;

                EditorGUILayout.LabelField("固定編號", id.ToString());
                if (category == Category.Gear)
                    EditorGUILayout.LabelField("裝備欄", new Gear { kind = (GearKind)id }.Slot.ToString());
                string key = NameKey(category, id);
                string description = DescriptionKey(category, id);
                DrawText(strings, key, "名稱");
                DrawText(strings, description, "說明");
                DrawFields(entry);
                if (category == Category.Enemies)
                    DrawDrops(catalog, id);
                break;
            }
            EditorGUILayout.EndScrollView();
        }

        private static void DrawDrops(ItemCatalog catalog, int id)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("掉落設定", EditorStyles.boldLabel);
            var data = new SerializedObject(catalog);
            SerializedProperty entries = data.FindProperty("enemyDrops");
            for (int index = 0; index < entries.arraySize; index++)
            {
                SerializedProperty entry = entries.GetArrayElementAtIndex(index);
                if (entry.FindPropertyRelative("enemy").intValue != id)
                    continue;
                EditorGUILayout.PropertyField(entry.FindPropertyRelative("drops"), true);
                EditorGUILayout.PropertyField(entry.FindPropertyRelative("bossReward"));
                data.ApplyModifiedProperties();
                return;
            }

            if (GUILayout.Button("新增此敵人的掉落設定"))
            {
                Undo.RecordObject(catalog, "新增敵人掉落");
                catalog.AddEnemyDropTable((EnemyKind)id);
                EditorUtility.SetDirty(catalog);
            }
        }

        private static void DrawFields(SerializedProperty entry)
        {
            SerializedProperty child = entry.Copy();
            SerializedProperty end = entry.GetEndProperty();
            if (!child.NextVisible(true))
                return;
            do
            {
                if (child.name != "kind")
                    EditorGUILayout.PropertyField(child, true);
            }
            while (child.NextVisible(false) && !SerializedProperty.EqualContents(child, end));
        }

        private static string NameKey(Category kind, int id) => kind switch
        {
            Category.Gear => $"gear.{(GearKind)id}.name",
            Category.Cargo => (CargoKind)id == CargoKind.CounterfeitRecoveryPotion ? "collection.counterfeit" : $"cargo.{(CargoKind)id}.name",
            Category.Enemies => ExpeditionTurns.EnemyNameKey((EnemyKind)id),
            _ => $"formula.{(ResearchFormula)id}.name"
        };

        private static string DescriptionKey(Category kind, int id) => kind switch
        {
            Category.Gear => $"gear.{(GearKind)id}.description",
            Category.Cargo => $"cargo.{(CargoKind)id}.description",
            Category.Enemies => $"collection.enemy.{(EnemyKind)id}",
            _ => $"formula.{(ResearchFormula)id}.description"
        };

        private static void DrawText(StringTableCollection strings, string key, string label)
        {
            EditorGUILayout.LabelField(key, EditorStyles.miniLabel);
            if (strings == null)
                return;
            DrawLocale(strings, key, "zh-Hant", "繁中" + label);
            DrawLocale(strings, key, "en", "英文" + label);
        }

        private static void DrawLocale(StringTableCollection strings, string key, string locale, string label)
        {
            string before = ReadText(strings, locale, key);
            string after = EditorGUILayout.DelayedTextField(label, before);
            if (before != after)
                SetText(strings, locale, key, after);
        }

        private static string ReadText(StringTableCollection strings, string locale, string key) => strings == null ||
            strings.GetTable(new LocaleIdentifier(locale)) is not StringTable table ? "" : table.GetEntry(key)?.Value ?? "";

        private static void SetText(StringTableCollection strings, string locale, string key, string value)
        {
            if (strings.GetTable(new LocaleIdentifier(locale)) is not StringTable table)
                return;
            Undo.RecordObjects(new UnityEngine.Object[] { table, strings.SharedData }, "編輯品項翻譯");
            table.AddEntry(key, value);
            EditorUtility.SetDirty(table);
            EditorUtility.SetDirty(strings.SharedData);
        }
    }
}
