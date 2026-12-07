using UnityEngine;
using UnityEngine.InputSystem;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionController
    {
        [SerializeField] private Camera worldCamera;
        [SerializeField, Min(1f)] private float dispatchCameraSize = 3.45f;
        private Vector3 cameraVelocity;
        private ExpeditionBoard cameraBoard;
        private ExpeditionMap map;

        private bool UpdateMapInput(Keyboard keyboard)
        {
            if (map != null)
            {
                if (keyboard.mKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame)
                {
                    CloseMap();
                    Refresh();
                }
                return true;
            }
            if (!keyboard.mKey.wasPressedThisFrame || cargoOpen)
                return false;
            OpenMap();
            return true;
        }

        private void OpenMap()
        {
            SetAim(false);
            HideInspection();
            Canvas canvas = guidance.GetComponentInParent<Canvas>();
            map = ExpeditionMap.Show(canvas.transform, guidance.font, turns);
            if (fieldButtons != null && fieldButtons.Length != 0)
                fieldButtons[4].transform.parent.SetAsLastSibling();
            RefreshMouseControls();
        }

        private void CloseMap()
        {
            if (map != null)
                Destroy(map.gameObject);
            map = null;
        }

        private void LateUpdate()
        {
            FollowExpeditionCamera();
            PositionStatusStrips();
            if (IsOrientation && orientationWaypoint.gameObject.activeSelf)
                PlaceOrientationWaypoint();
        }

        private Vector2Int orientationTarget;

        private void PlaceOrientationWaypoint()
        {
            RectTransform marker = orientationWaypoint.rectTransform;
            Vector3 target = turns.Board.Center(orientationTarget) + Vector3.up * .4f;
            Vector2 viewport = worldCamera.WorldToViewportPoint(target);
            marker.anchorMin = viewport;
            marker.anchorMax = viewport;
            marker.anchoredPosition = Vector2.up * (3f + Mathf.Sin(Time.unscaledTime * 4f) * 3f);
        }

        private void FollowExpeditionCamera()
        {
            if (inMenu || turns?.State == null || worldCamera == null || !worldCamera.orthographic || !turns.UsesRoomExploration)
                return;

            ExpeditionBoard board = feedbackBoard != null ? feedbackBoard : turns.Board;
            worldCamera.orthographicSize = dispatchCameraSize;
            BoundsInt bounds = board.GroundBounds;
            Vector3 first = board.Center(new Vector2Int(bounds.xMin, bounds.yMin));
            Vector3 last = board.Center(new Vector2Int(bounds.xMax - 1, bounds.yMax - 1));
            float width = worldCamera.orthographicSize * worldCamera.aspect;
            float height = worldCamera.orthographicSize;
            Vector3 target = player.position;
            target.x = FollowAxis(target.x, first.x, last.x, width);
            target.y = FollowAxis(target.y, first.y, last.y, height);
            target.z = worldCamera.transform.position.z;
            if (cameraBoard != board)
            {
                cameraBoard = board;
                cameraVelocity = Vector3.zero;
                worldCamera.transform.position = target;
                return;
            }
            worldCamera.transform.position = Vector3.SmoothDamp(worldCamera.transform.position, target, ref cameraVelocity,
                .19f, Mathf.Infinity, Time.unscaledDeltaTime);
        }

        private static float FollowAxis(float value, float first, float last, float halfSize)
        {
            float low = first - .5f + halfSize;
            float high = last + .5f - halfSize;
            return low < high ? Mathf.Clamp(value, low, high) : (first + last) * .5f;
        }
    }
}
