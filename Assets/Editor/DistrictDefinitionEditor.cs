using Dandelion.Expedition;
using UnityEditor;
using UnityEngine;

namespace Dandelion.Editor
{
    [CustomEditor(typeof(DistrictDefinition))]
    public sealed class DistrictDefinitionEditor : UnityEditor.Editor
    {
        private int seed = 1;
        private DistrictFloorLayout[] preview;
        private string failure;

        public override void OnInspectorGUI()
        {
            if (DrawDefaultInspector())
            {
                preview = null;
                failure = null;
            }
            seed = EditorGUILayout.IntField("Preview seed", seed);
            if (GUILayout.Button("Generate and validate floors"))
                DistrictLayout.TryGenerate((DistrictDefinition)target, seed, out preview, out failure);
            if (failure != null)
                EditorGUILayout.HelpBox(failure, MessageType.Error);
            if (preview == null)
                return;
            for (int index = 0; index < preview.Length; index++)
                DrawFloor(preview[index], index + 1, index == preview.Length - 1);
        }

        private static void DrawFloor(DistrictFloorLayout floor, int number, bool final)
        {
            EditorGUILayout.LabelField($"Floor {number} · {(final ? "Evacuation" : "Freight lift")}", EditorStyles.boldLabel);
            Rect area = GUILayoutUtility.GetRect(120, Mathf.Min(240, floor.size.y * 7), GUILayout.ExpandWidth(true));
            float scale = Mathf.Min(area.width / floor.size.x, area.height / floor.size.y);
            EditorGUI.DrawRect(area, new Color(.12f, .14f, .17f));
            foreach (Vector2Int cell in floor.walls)
                DrawCell(cell, new Color(.3f, .34f, .4f), area, scale);
            foreach (Vector2Int cell in floor.walkable)
                DrawCell(cell, floor.refuge.Contains(cell) ? new Color(.25f, .55f, .69f) : new Color(.63f, .68f, .71f), area, scale);
            foreach (DistrictMarker marker in floor.markers)
                DrawCell(marker.cell, new Color(.87f, .71f, .32f), area, scale);
            foreach (DistrictEnemySpawn enemy in floor.enemies)
                DrawCell(enemy.cell, new Color(.87f, .33f, .34f), area, scale);
            DrawCell(floor.entry, new Color(.58f, .48f, .91f), area, scale);
            DrawCell(floor.exit, new Color(.23f, .79f, .45f), area, scale);
            EditorGUILayout.LabelField("Violet arrival · Green exit · Blue safe area · Yellow marker · Red enemy", EditorStyles.miniLabel);
        }

        private static void DrawCell(Vector2Int cell, Color color, Rect area, float scale)
        {
            var pixel = new Rect(area.x + cell.x * scale, area.yMax - (cell.y + 1) * scale, scale, scale);
            EditorGUI.DrawRect(pixel, color);
        }
    }
}
