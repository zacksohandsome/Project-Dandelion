using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace Dandelion.Editor
{
    public static class RoomLayoutImporter
    {
        public const string ExamplePath = "Assets/Data/Prototype/SingleRoomLayout.txt";
        private const string TilesPath = "Assets/Data/Prototype/";
        private const string SpritesPath = "Assets/Art/Prototype/";
        private const string PrefabsPath = "Assets/Prefab/Prototype/";

        public static bool TryImport(string source, out GameObject room, out string error, Scene destination = default)
        {
            room = null;
            string[] rows = (source ?? "").Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
            error = Validate(rows);
            if (error != null)
                return false;

            TileBase floor = AssetDatabase.LoadAssetAtPath<TileBase>(TilesPath + "Floor.asset");
            TileBase wall = AssetDatabase.LoadAssetAtPath<TileBase>(TilesPath + "Wall.asset");
            TileBase shelf = AssetDatabase.LoadAssetAtPath<TileBase>(TilesPath + "Shelf.asset");
            var markers = new Dictionary<char, Marker>
            {
                ['S'] = new("Spawn", prefab: "Worker"),
                ['E'] = new("Exit", sprite: "Exit"),
                ['P'] = new("Floor Switch", sprite: "FloorSwitch"),
                ['C'] = new("Low Box", sprite: "LowBox"),
                ['V'] = new("Pallet Tug", prefab: "Pallet Tug"),
                ['T'] = new("Trap Pickup", sprite: "Trap")
            };
            if (floor == null || wall == null || shelf == null || !AssetsAvailable(markers))
            {
                error = "One or more prototype art assets are missing. Restore the prototype Tile and Prefab assets before importing.";
                return false;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Import text room");
            try
            {
                room = new GameObject("Imported Room", typeof(Grid));
                if (destination.IsValid())
                    SceneManager.MoveGameObjectToScene(room, destination);
                Undo.RegisterCreatedObjectUndo(room, "Import text room");
                Tilemap ground = CreateMap(room.transform, "Floor", 0);
                Tilemap obstacles = CreateMap(room.transform, "Walls and shelves", 1);
                var markerRoot = new GameObject("Markers");
                Undo.RegisterCreatedObjectUndo(markerRoot, "Create room markers");
                Undo.SetTransformParent(markerRoot.transform, room.transform, "Parent room markers");

                for (int row = 0; row < rows.Length; row++)
                {
                    for (int column = 0; column < rows[row].Length; column++)
                    {
                        char symbol = rows[row][column];
                        var cell = new Vector3Int(column, rows.Length - row - 1, 0);
                        ground.SetTile(cell, floor);
                        if (symbol is '#' or 'H')
                            obstacles.SetTile(cell, symbol == '#' ? wall : shelf);
                        if (markers.TryGetValue(symbol, out Marker marker))
                            CreateMarker(marker, markerRoot.transform, ground.GetCellCenterWorld(cell));
                    }
                }

                if (!EditorSceneManager.IsPreviewScene(room.scene))
                    EditorSceneManager.MarkSceneDirty(room.scene);
                Undo.CollapseUndoOperations(undoGroup);
                return true;
            }
            catch (Exception)
            {
                Undo.RevertAllDownToGroup(undoGroup);
                room = null;
                throw;
            }
        }

        private static string Validate(string[] rows)
        {
            int width = rows[0].Length;
            if (width == 0)
                return "Enter a room layout on line 1.";

            bool hasSpawn = false;
            bool hasExit = false;
            for (int row = 0; row < rows.Length; row++)
            {
                if (rows[row].Length != width)
                    return $"Line {row + 1} has {rows[row].Length} columns. Expected {width}.";
                for (int column = 0; column < width; column++)
                {
                    char symbol = rows[row][column];
                    if ("#.HSEPCVT".IndexOf(symbol) < 0)
                        return $"Unexpected character U+{(int)symbol:X4} at line {row + 1}, column {column + 1}.";
                    if ((symbol == 'S' && hasSpawn) || (symbol == 'E' && hasExit))
                        return $"Duplicate '{symbol}' at line {row + 1}, column {column + 1}.";
                    hasSpawn |= symbol == 'S';
                    hasExit |= symbol == 'E';
                }
            }
            if (!hasSpawn)
                return "The layout needs one spawn marker 'S'.";
            return hasExit ? null : "The layout needs one exit marker 'E'.";
        }

        private static bool AssetsAvailable(Dictionary<char, Marker> markers)
        {
            foreach (Marker marker in markers.Values)
            {
                if (marker.Prefab == null && marker.Sprite == null)
                    return false;
            }
            return true;
        }

        private static Tilemap CreateMap(Transform room, string name, int sortingOrder)
        {
            var child = new GameObject(name, typeof(Tilemap), typeof(TilemapRenderer));
            Undo.RegisterCreatedObjectUndo(child, "Create room Tilemap");
            Undo.SetTransformParent(child.transform, room, "Parent room Tilemap");
            child.GetComponent<TilemapRenderer>().sortingOrder = sortingOrder;
            return child.GetComponent<Tilemap>();
        }

        private static void CreateMarker(Marker marker, Transform parent, Vector3 position)
        {
            GameObject item;
            if (marker.Prefab != null)
            {
                item = (GameObject)PrefabUtility.InstantiatePrefab(marker.Prefab, parent);
            }
            else
            {
                item = new GameObject(marker.Name, typeof(SpriteRenderer));
                item.transform.SetParent(parent, false);
                var renderer = item.GetComponent<SpriteRenderer>();
                renderer.sprite = marker.Sprite;
                renderer.sortingOrder = 4;
            }
            item.name = marker.Name;
            item.transform.position = position;
            Undo.RegisterCreatedObjectUndo(item, "Create room marker");
        }

        private readonly struct Marker
        {
            public readonly string Name;
            public readonly GameObject Prefab;
            public readonly Sprite Sprite;

            public Marker(string name, string sprite = null, string prefab = null)
            {
                Name = name;
                Sprite = sprite == null ? null : AssetDatabase.LoadAssetAtPath<Sprite>(SpritesPath + sprite + ".png");
                Prefab = prefab == null ? null : AssetDatabase.LoadAssetAtPath<GameObject>(PrefabsPath + prefab + ".prefab");
            }
        }
    }

}
