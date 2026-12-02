using UnityEngine;
using UnityEngine.InputSystem;

namespace Dandelion.Prototype
{
    public static class GridKeyboard
    {
        public static int MenuStep(Keyboard keyboard)
        {
            int up = keyboard.wKey.wasPressedThisFrame || keyboard.upArrowKey.wasPressedThisFrame ? 1 : 0;
            int down = keyboard.sKey.wasPressedThisFrame || keyboard.downArrowKey.wasPressedThisFrame ? 1 : 0;
            return down - up;
        }

        public static Vector2Int Direction(Keyboard keyboard)
        {
            if (keyboard.numpad7Key.isPressed) return new Vector2Int(-1, 1);
            if (keyboard.numpad9Key.isPressed) return Vector2Int.one;
            if (keyboard.numpad1Key.isPressed) return -Vector2Int.one;
            if (keyboard.numpad3Key.isPressed) return new Vector2Int(1, -1);
            int right = keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed || keyboard.numpad6Key.isPressed ? 1 : 0;
            int left = keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed || keyboard.numpad4Key.isPressed ? 1 : 0;
            int up = keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed || keyboard.numpad8Key.isPressed ? 1 : 0;
            int down = keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed || keyboard.numpad2Key.isPressed ? 1 : 0;
            return new Vector2Int(right - left, up - down);
        }
    }
}
