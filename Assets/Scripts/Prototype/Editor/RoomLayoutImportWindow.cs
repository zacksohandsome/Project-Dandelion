using UnityEditor;
using UnityEngine;

namespace Dandelion.Editor
{
    public sealed class RoomLayoutImportWindow : EditorWindow
    {
        [SerializeField] private string layout = "";
        private string error;
        private Vector2 scroll;

        [MenuItem("Dandelion/Import Text Room")]
        private static void Open() => GetWindow<RoomLayoutImportWindow>("Import Text Room");

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Room layout", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("# wall   H shelf   . floor   S spawn   E exit   P switch   C box   V tug   T trap", EditorStyles.wordWrappedLabel);
            if (GUILayout.Button("Load single-room example"))
            {
                var example = AssetDatabase.LoadAssetAtPath<TextAsset>(RoomLayoutImporter.ExamplePath);
                layout = example == null ? "" : example.text;
                error = null;
            }
            scroll = EditorGUILayout.BeginScrollView(scroll);
            layout = EditorGUILayout.TextArea(layout, GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
            if (error != null)
                EditorGUILayout.HelpBox(error, MessageType.Error);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("Create room in active scene") && RoomLayoutImporter.TryImport(layout, out GameObject room, out error))
                    Selection.activeGameObject = room;
            }
        }
    }
}
