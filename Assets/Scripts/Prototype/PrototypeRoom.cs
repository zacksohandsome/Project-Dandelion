using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

namespace Dandelion.Prototype
{
    public sealed class PrototypeRoom : MonoBehaviour
    {
        private enum Mode { Explore, Aim, PlaceTrap }

        [SerializeField] private AttackPattern attackPattern;
        [SerializeField] private Tilemap floor;
        [SerializeField] private Tilemap obstacles;
        [SerializeField] private Tilemap danger;
        [SerializeField] private Tilemap target;
        [SerializeField] private TileBase dangerTile;
        [SerializeField] private TileBase targetTile;
        [SerializeField] private Camera roomCamera;
        [SerializeField] private Transform player;
        [SerializeField] private Transform cart;
        [SerializeField] private Transform cartVisual;
        [SerializeField] private Transform box;
        [SerializeField] private SpriteRenderer floorSwitch;
        [SerializeField] private Transform plate;
        [SerializeField] private Transform pickup;
        [SerializeField] private Transform trap;
        [SerializeField] private Transform exit;
        [SerializeField] private Text status;
        [SerializeField] private Text instructions;
        [SerializeField] private Text history;
        [SerializeField] private Text inspection;
        [SerializeField] private GameObject resultPanel;
        [SerializeField] private Text resultLabel;
        [SerializeField] private AudioSource feedback;
        [SerializeField] private AudioClip[] cues;
        [SerializeField] private Transform examBarrier;
        [SerializeField] private Text examPrompt;

        private readonly List<Frame> frames = new();
        private readonly Queue<string> messages = new();
        private RoomRules rules;
        private Vector2Int playerStart;
        private Vector2Int cartStart;
        private Vector2Int boxStart;
        private Vector2Int direction = Vector2Int.right;
        private Mode mode;
        private bool busy;
        private bool fast;
        private bool releaseMovement;
        private bool startChord;
        private float nextStep;

        private void Awake()
        {
            playerStart = CellAt(player.position);
            cartStart = CellAt(cart.position);
            boxStart = CellAt(box.position);
            Restart();
        }

        public void Restart()
        {
            StopAllCoroutines();
            busy = false;
            mode = Mode.Explore;
            direction = Vector2Int.right;
            releaseMovement = true;
            startChord = false;
            nextStep = 0;
            frames.Clear();
            messages.Clear();
            Vector2Int? barrierCell = examBarrier == null ? null : CellAt(examBarrier.position);
            rules = new RoomRules(Blocked, attackPattern, playerStart, cartStart, boxStart,
                CellAt(floorSwitch.transform.position), CellAt(plate.position), CellAt(pickup.position), CellAt(exit.position), barrierCell);
            rules.Cue += Record;
            resultPanel.SetActive(false);
            history.text = "Reach the evacuation gate.";
            Render(new Frame(rules));
            RefreshHud();
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || busy || !Application.isFocused)
                return;

            if (rules.Result != RoomResult.Exploring)
            {
                if (keyboard.rKey.wasPressedThisFrame)
                    Restart();
                return;
            }

            if (keyboard.tabKey.wasPressedThisFrame)
            {
                fast = !fast;
                RefreshHud();
            }

            Vector2Int movement = ReadDirection(keyboard);
            if (movement == Vector2Int.zero)
            {
                releaseMovement = false;
                startChord = false;
            }

            if (mode != Mode.Explore)
            {
                UpdateTargeting(keyboard, movement);
                return;
            }

            UpdateInspection();
            if (keyboard.fKey.wasPressedThisFrame)
            {
                SetMode(Mode.Aim);
                return;
            }
            if (keyboard.digit1Key.wasPressedThisFrame && rules.HasTrap)
            {
                SetMode(Mode.PlaceTrap);
                return;
            }
            if (keyboard.spaceKey.wasPressedThisFrame || keyboard.numpad5Key.wasPressedThisFrame)
            {
                Perform(RoomAction.Wait);
                return;
            }
            if (keyboard.eKey.wasPressedThisFrame)
            {
                Perform(RoomAction.PickUp);
                return;
            }
            if (movement == Vector2Int.zero || releaseMovement)
                return;

            if (!startChord)
            {
                startChord = true;
                nextStep = Time.unscaledTime + 0.045f;
            }
            if (Time.unscaledTime < nextStep)
                return;

            direction = movement;
            nextStep = Time.unscaledTime + 0.135f;
            releaseMovement = rules.CartHealth > 0 && rules.Player + movement == rules.Cart;
            Perform(RoomAction.Move, movement);
        }

        private void UpdateTargeting(Keyboard keyboard, Vector2Int movement)
        {
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                SetMode(Mode.Explore);
                return;
            }

            if (!releaseMovement && movement != Vector2Int.zero)
                direction = movement;
            else if (Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 0)
            {
                Vector2 offset = MouseWorld() - (Vector2)floor.GetCellCenterWorld((Vector3Int)rules.Player);
                if (offset.sqrMagnitude >= 0.25f)
                {
                    int octant = Mathf.RoundToInt(Mathf.Atan2(offset.y, offset.x) / (Mathf.PI / 4));
                    direction = Vector2Int.RoundToInt(new Vector2(Mathf.Cos(octant * Mathf.PI / 4), Mathf.Sin(octant * Mathf.PI / 4)));
                }
            }

            RefreshTarget();
            UpdateInspection();
            if (keyboard.fKey.wasPressedThisFrame || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame))
                Perform(mode == Mode.Aim ? RoomAction.Attack : RoomAction.PlaceTrap, direction);
        }

        private void SetMode(Mode value)
        {
            mode = value;
            releaseMovement = true;
            startChord = false;
            RefreshTarget();
            RefreshHud();
        }

        private void Perform(RoomAction action, Vector2Int offset = default)
        {
            frames.Clear();
            if (!rules.Act(action, offset))
            {
                history.text = action == RoomAction.PickUp ? "Stand on the pickup and press E." : "That cell is blocked.";
                return;
            }

            if (mode != Mode.Explore)
                SetMode(Mode.Explore);
            StartCoroutine(PlayTurn());
        }

        private IEnumerator PlayTurn()
        {
            busy = true;
            foreach (Frame frame in frames)
            {
                Render(frame);
                if (!string.IsNullOrEmpty(frame.Message))
                {
                    messages.Enqueue(frame.Message);
                    if (messages.Count > 3)
                        messages.Dequeue();
                    history.text = string.Join("\n", messages);
                }

                int clipIndex = (int)frame.Cue.GetValueOrDefault();
                if (clipIndex < cues.Length && cues[clipIndex] != null)
                    feedback.PlayOneShot(cues[clipIndex]);

                float duration = frame.Cue is RoomCue.Move or RoomCue.Dash ? 0.09f : 0.17f;
                yield return new WaitForSecondsRealtime(fast ? duration * 0.35f : duration);
            }

            Render(new Frame(rules));
            RefreshHud();
            busy = false;
            if (rules.Result == RoomResult.Exploring)
                yield break;

            resultLabel.text = rules.Result switch
            {
                RoomResult.Escaped when examBarrier != null => "Entry test complete",
                RoomResult.Escaped => "Evacuation complete",
                _ => "Shift ended"
            };
            resultPanel.SetActive(true);
        }

        private void Record(RoomCue cue, Vector2Int cell, string message) => frames.Add(new Frame(rules, cue, cell, message));

        private void Render(Frame frame)
        {
            Place(player, frame.Player);
            Place(cart, frame.Cart);
            Place(box, frame.Box);
            cart.gameObject.SetActive(frame.CartHealth > 0);
            cartVisual.localScale = frame.Warning.Length > 0 ? new Vector3(1.07f, 0.87f, 1) : Vector3.one;
            cartVisual.localRotation = Quaternion.Euler(0, 0, frame.Cue == RoomCue.Dash ? -9 : 0);
            pickup.gameObject.SetActive(frame.HasPickup);
            trap.gameObject.SetActive(frame.Trap.HasValue);
            if (frame.Trap.HasValue)
                Place(trap, frame.Trap.Value);
            if (examBarrier != null)
                examBarrier.gameObject.SetActive(frame.BarrierIntact);
            floorSwitch.color = frame.SwitchPressed ? new Color(0.7f, 1f, 0.62f) : Color.white;
            plate.localScale = frame.Cue == RoomCue.Plate ? Vector3.one * 1.16f : Vector3.one;
            danger.ClearAllTiles();
            foreach (Vector2Int cell in frame.Warning)
                danger.SetTile((Vector3Int)cell, dangerTile);
            if (busy)
            {
                target.ClearAllTiles();
                if (frame.Cue is RoomCue.Damage or RoomCue.Attack)
                    target.SetTile((Vector3Int)frame.Cell, targetTile);
            }
            status.text = $"HP {frame.PlayerHealth}/10     •     Basic tool     •     Turn {rules.Turn}";
            if (examPrompt != null)
                examPrompt.text = ExamHint(frame);
        }

        private string ExamHint(Frame frame)
        {
            if (!frame.BarrierIntact)
                return "Pass the broken barrier and reach the green evacuation marker.";
            if (frame.Warning.Length > 0)
                return "Orange stripes mark the next charge. Press Space and watch what the box hits.";
            return frame.Player == playerStart
                ? "Move up into the receiving lane to get the tug's attention."
                : "Press the cyan floor switch. Its drop plate can break the barrier at the gate.";
        }

        private void RefreshHud()
        {
            string speed = fast ? "Fast" : "Normal";
            instructions.text = mode switch
            {
                Mode.Aim => "Aim with direction or mouse  •  F / click strike  •  Esc cancel",
                Mode.PlaceTrap => "Choose adjacent cell  •  F / click place  •  Esc cancel",
                _ => $"WASD / arrows / keypad move  •  Space wait  •  F aim  •  E pick up  •  1 trap {(rules.HasTrap ? "(ready)" : "(empty)")}  •  Tab speed ({speed})"
            };
        }

        private void RefreshTarget()
        {
            target.ClearAllTiles();
            if (mode == Mode.PlaceTrap)
                target.SetTile((Vector3Int)(rules.Player + direction), targetTile);
            if (mode == Mode.Aim)
            {
                foreach (Vector2Int cell in rules.AttackCells(direction))
                    target.SetTile((Vector3Int)cell, targetTile);
            }
        }

        private void UpdateInspection()
        {
            bool pointingAtCart = Mouse.current != null && CellAt(MouseWorld()) == rules.Cart && rules.CartHealth > 0;
            inspection.text = pointingAtCart ? $"Pallet tug  •  HP {rules.CartHealth}/6  •  DEF 0  •  EVA 0%{(target.HasTile((Vector3Int)rules.Cart) ? "  •  Hit 100%" : "")}" : "";
        }

        private Vector2 MouseWorld() => roomCamera.ScreenToWorldPoint(Mouse.current.position.ReadValue());

        private void OnApplicationFocus(bool focused)
        {
            if (focused)
                releaseMovement = true;
        }

        private bool Blocked(Vector2Int cell) => !floor.HasTile((Vector3Int)cell) || obstacles.HasTile((Vector3Int)cell);

        private Vector2Int CellAt(Vector3 position) => (Vector2Int)floor.WorldToCell(position);

        private void Place(Transform item, Vector2Int cell) => item.position = floor.GetCellCenterWorld((Vector3Int)cell);

        private static Vector2Int ReadDirection(Keyboard keyboard)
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

        private readonly struct Frame
        {
            public readonly Vector2Int Player;
            public readonly Vector2Int Cart;
            public readonly Vector2Int Box;
            public readonly Vector2Int? Trap;
            public readonly int PlayerHealth;
            public readonly int CartHealth;
            public readonly bool HasPickup;
            public readonly bool SwitchPressed;
            public readonly bool BarrierIntact;
            public readonly Vector2Int[] Warning;
            public readonly RoomCue? Cue;
            public readonly Vector2Int Cell;
            public readonly string Message;

            public Frame(RoomRules rules, RoomCue? cue = null, Vector2Int cell = default, string message = "")
            {
                Player = rules.Player;
                Cart = rules.Cart;
                Box = rules.Box;
                Trap = rules.Trap;
                PlayerHealth = rules.PlayerHealth;
                CartHealth = rules.CartHealth;
                HasPickup = rules.HasPickup;
                SwitchPressed = rules.SwitchPressed;
                BarrierIntact = rules.BarrierIntact;
                Warning = new List<Vector2Int>(rules.Warning).ToArray();
                Cue = cue;
                Cell = cell;
                Message = message;
            }
        }
    }
}
