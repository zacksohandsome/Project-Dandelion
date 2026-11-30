using Dandelion.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace Dandelion.Tests
{
    public sealed class RoomLayoutImporterTests
    {
        private Scene workspace;
        private int undoGroup;

        [SetUp]
        public void OpenWorkspace()
        {
            workspace = EditorSceneManager.NewPreviewScene();
            Undo.IncrementCurrentGroup();
            undoGroup = Undo.GetCurrentGroup();
        }

        [TearDown]
        public void CloseWorkspace()
        {
            Undo.RevertAllDownToGroup(undoGroup);
            EditorSceneManager.ClosePreviewScene(workspace);
        }

        [TestCase("", "line 1")]
        [TestCase("SE\n#", "Line 2")]
        [TestCase("S@E", "line 1, column 2")]
        [TestCase("SS.E", "line 1, column 2")]
        [TestCase("..E", "spawn")]
        [TestCase("S..", "exit")]
        public void InvalidInputReportsLocationOrMissingMarkerWithoutCreatingObjects(string layout, string reason)
        {
            int rootCount = workspace.rootCount;
            Assert.That(RoomLayoutImporter.TryImport(layout, out GameObject room, out string error, workspace), Is.False);
            Assert.That(room, Is.Null);
            Assert.That(error, Does.Contain(reason));
            Assert.That(workspace.rootCount, Is.EqualTo(rootCount));
        }

        [Test]
        public void ReimportKeepsManualTileAndMarkerChanges()
        {
            string example = AssetDatabase.LoadAssetAtPath<TextAsset>(RoomLayoutImporter.ExamplePath).text;
            Assert.That(RoomLayoutImporter.TryImport(example, out GameObject first, out string error, workspace), Is.True, error);
            var editedTile = new Vector3Int(4, 4, 0);
            Tilemap firstObstacles = first.transform.Find("Walls and shelves").GetComponent<Tilemap>();
            firstObstacles.SetTile(editedTile, null);
            Transform movedSwitch = first.transform.Find("Markers/Floor Switch");
            movedSwitch.position += Vector3.up;

            Assert.That(RoomLayoutImporter.TryImport(example, out GameObject second, out error, workspace), Is.True, error);
            Assert.That(first, Is.Not.EqualTo(second));
            Assert.That(firstObstacles.HasTile(editedTile), Is.False);
            Assert.That(movedSwitch.position, Is.EqualTo(new Vector3(4.5f, 4.5f, 0)));
            Assert.That(second.transform.Find("Walls and shelves").GetComponent<Tilemap>().HasTile(editedTile), Is.True);
            Assert.That(second.transform.Find("Markers/Floor Switch").position, Is.EqualTo(new Vector3(4.5f, 3.5f, 0)));
        }
    }
}
