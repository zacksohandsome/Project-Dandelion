using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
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
        [SerializeField] private Text examObjective;
        [SerializeField] private Text examMarker;
        [SerializeField] private Vector2Int examReceivingCell;
        [SerializeField] private Vector2Int examBypassEntrance;
        [SerializeField] private Vector2Int examBypassEnd;
        [SerializeField] private Text roomHeading;
        [SerializeField] private Text retryLabel;
        [SerializeField] private Button[] pointerActions;

        public event System.Action<RoomResult> Finished;

        private readonly List<Frame> frames = new();
        private readonly Queue<string> messages = new();
        private RoomRules rules;
        private Vector2Int playerStart;
        private Vector2Int cartStart;
        private Vector2Int boxStart;
        private Vector2Int direction = Vector2Int.right;
        private Mode mode;
        private bool busy;
        private bool menuOpen;
        private bool fast;
        private bool releaseMovement;
        private bool startChord;
        private float nextStep;
        private Vector2Int examTarget;

        private void Awake()
        {
            playerStart = CellAt(player.position);
            cartStart = CellAt(cart.position);
            boxStart = CellAt(box.position);
            BindPointerActions();
            Restart();
        }

        private void OnEnable() => GameText.Changed += RefreshLanguage;
        private void OnDisable() => GameText.Changed -= RefreshLanguage;

        private void RefreshLanguage()
        {
            if (pointerActions != null && pointerActions.Length == 4)
            {
                pointerActions[0].GetComponentInChildren<Text>().text = GameText.Get("mouse.wait", "Wait");
                pointerActions[1].GetComponentInChildren<Text>().text = GameText.Get("mouse.pickup", "Pick up");
                pointerActions[2].GetComponentInChildren<Text>().text = GameText.Get("mouse.aim", "Aim [F]");
                pointerActions[3].GetComponentInChildren<Text>().text = GameText.Get("mouse.trap", "Place trap");
            }
            if (roomHeading != null)
                roomHeading.text = GameText.Ui(examBarrier != null ? "RECEIVING  /  ENTRY TEST" : "RECEIVING  /  EVACUATION TEST");
            if (retryLabel != null)
                retryLabel.text = GameText.Ui("Retry  [R]");
            if (examObjective != null)
                examObjective.text = GameText.Get("entry.objective", "Objective   •   Open the evacuation route with the drop plate");
            if (rules == null)
                return;
            RefreshHud();
            if (!busy)
                RefreshStatus(new Frame(rules));
            if (messages.Count == 0)
                history.text = GameText.Ui("Reach the evacuation gate.");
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
            Render(new Frame(rules));
            RefreshLanguage();
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (menuOpen || busy || !Application.isFocused)
                return;

            if (rules.Result != RoomResult.Exploring)
            {
                if (keyboard != null && keyboard.rKey.wasPressedThisFrame)
                    Restart();
                return;
            }

            if (mode == Mode.Explore && MoveByPointer())
                return;
            if (keyboard == null)
            {
                if (mode != Mode.Explore)
                    UpdateTargeting(null, Vector2Int.zero);
                return;
            }
            if (keyboard.tabKey.wasPressedThisFrame)
            {
                fast = !fast;
                RefreshHud();
            }

            Vector2Int movement = GridKeyboard.Direction(keyboard);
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
            if ((keyboard != null && keyboard.escapeKey.wasPressedThisFrame) ||
                (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame))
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
            bool clicked = ClickedRoom();
            if (clicked)
            {
                Vector2Int delta = CellAt(MouseWorld()) - rules.Player;
                if (delta == Vector2Int.zero)
                    return;
                direction = GridGeometry.Direction(delta);
            }
            if ((keyboard != null && keyboard.fKey.wasPressedThisFrame) || clicked)
                Perform(mode == Mode.Aim ? RoomAction.Attack : RoomAction.PlaceTrap, direction);
        }

        private bool ClickedRoom()
        {
            if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame)
                return false;
            EventSystem events = EventSystem.current;
            if (events == null)
                return true;
            var hits = new List<RaycastResult>();
            events.RaycastAll(new PointerEventData(events) { position = Mouse.current.position.ReadValue() }, hits);
            foreach (RaycastResult hit in hits)
                if (hit.gameObject.GetComponentInParent<Button>() != null)
                    return false;
            return true;
        }

        private bool MoveByPointer()
        {
            if (!ClickedRoom())
                return false;
            Vector2Int cell = CellAt(MouseWorld());
            if (cell == rules.Player)
            {
                if (CellAt(pickup.position) == cell)
                    Perform(RoomAction.PickUp);
                return true;
            }
            Vector2Int step = cell - rules.Player;
            if (GridGeometry.Distance(cell, rules.Player) == 1 && !Blocked(cell))
            {
                direction = step;
                Perform(RoomAction.Move, step);
            }
            return true;
        }

        private void BindPointerActions()
        {
            if (pointerActions == null || pointerActions.Length == 0)
                return;
            pointerActions[0].onClick.AddListener(() => { if (CanClickAction()) Perform(RoomAction.Wait); });
            pointerActions[1].onClick.AddListener(() => { if (CanClickAction()) Perform(RoomAction.PickUp); });
            pointerActions[2].onClick.AddListener(() => { if (CanClickAction()) SetMode(mode == Mode.Aim ? Mode.Explore : Mode.Aim); });
            pointerActions[3].onClick.AddListener(() => { if (CanClickAction() && rules.HasTrap) SetMode(mode == Mode.PlaceTrap ? Mode.Explore : Mode.PlaceTrap); });
        }

        public void SetMenuOpen(bool open)
        {
            menuOpen = open;
            releaseMovement = true;
            startChord = false;
        }

        private bool CanClickAction() => !menuOpen && !busy && rules.Result == RoomResult.Exploring;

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
                history.text = GameText.Ui(action == RoomAction.PickUp ? "Stand on the pickup and press E." : "That cell is blocked.");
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
                    messages.Enqueue(GameText.Ui(frame.Message));
                    if (messages.Count > 3)
                        messages.Dequeue();
                    history.text = string.Join("\n", messages);
                }

                int clipIndex = (int)frame.Cue.GetValueOrDefault();
                if (clipIndex < cues.Length && cues[clipIndex] != null)
                    feedback.PlayOneShot(cues[clipIndex], GamePreferences.EffectsVolume);

                float duration = frame.Cue is RoomCue.Move or RoomCue.Dash ? 0.09f : 0.17f;
                yield return new WaitForSecondsRealtime(fast ? duration * 0.35f : duration);
            }

            Render(new Frame(rules));
            RefreshHud();
            busy = false;
            if (rules.Result == RoomResult.Exploring)
                yield break;

            resultLabel.text = GameText.Ui(rules.Result switch
            {
                RoomResult.Escaped when examBarrier != null => "Entry test complete",
                RoomResult.Escaped => "Evacuation complete",
                _ => "Shift ended"
            });
            resultPanel.SetActive(true);
            if (examMarker != null)
                examMarker.gameObject.SetActive(false);
            Finished?.Invoke(rules.Result);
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
            RefreshStatus(frame);
        }

        private void RefreshStatus(Frame frame)
        {
            status.text = GameText.Get("entry.status", "HP {0}/10     •     Basic tool     •     Turn {1}", frame.PlayerHealth, rules.Turn);
            if (examPrompt != null)
                RefreshExamGuide(frame);
        }

        private void RefreshExamGuide(Frame frame)
        {
            (examTarget, examPrompt.text) = ExamGuide(frame);
            if (examMarker != null)
                examMarker.gameObject.SetActive(rules.Result == RoomResult.Exploring);
        }

        private (Vector2Int Target, string Instruction) ExamGuide(Frame frame)
        {
            if (rules.Result == RoomResult.Escaped)
                return (frame.Player, GameText.Get("entry.step.complete", "Complete   •   The evacuation gate has been reached."));
            if (rules.Result == RoomResult.Defeated)
                return (frame.Player, GameText.Get("entry.step.retry", "Press R to reset the room and try the chain again."));
            if (!frame.BarrierIntact)
            {
                if (frame.Player.x < examBypassEnd.x)
                {
                    if (frame.Player.y == examBypassEntrance.y && frame.CartHealth > 0 && frame.Cart == frame.Player + Vector2Int.right)
                        return (frame.Cart, GameText.Get("entry.step.tugBlocks", "The tug blocks the aisle. Press Right to strike it, then continue."));
                    if (frame.Player.y == examBypassEntrance.y)
                        return (examBypassEnd, GameText.Get("entry.step.followBypass", "Continue right along the upper aisle."));
                    Vector2Int targetCell = frame.Player.y < examBypassEntrance.y && frame.Player.x <= examBypassEntrance.x
                        ? examBypassEntrance : examBypassEnd;
                    return (targetCell, GameText.Get("entry.step.bypass", "Move right, then use the upper aisle to go around the crate and tug."));
                }
                return (CellAt(exit.position), GameText.Get("entry.step.exit", "Follow the open aisle to the green evacuation marker."));
            }
            if (frame.Warning.Length > 0)
            {
                int crateIndex = System.Array.IndexOf(frame.Warning, frame.Box);
                int playerIndex = System.Array.IndexOf(frame.Warning, frame.Player);
                if (crateIndex >= 0 && (playerIndex < 0 || crateIndex < playerIndex))
                    return (frame.Box, GameText.Get("entry.step.wait", "Press Space once. The tug will push the crate onto the cyan switch."));
                if (playerIndex >= 0)
                    return (FindCover(frame), GameText.Get("entry.step.clear", "Move off the orange cells this turn to avoid the tug's charge."));
            }
            if (frame.CartHealth == 0)
                return (CellAt(floorSwitch.transform.position), GameText.Get("entry.step.switch", "Step on the cyan switch to drop the plate and open the barrier."));
            if (frame.Player.y == examReceivingCell.y)
                return (CellAt(floorSwitch.transform.position), GameText.Get("entry.step.lineup", "Wait for the tug to line up with the crate, or step on the cyan switch."));
            return (examReceivingCell, frame.Player.y < examReceivingCell.y
                ? GameText.Get("entry.step.enter", "Press W or Up to enter the marked receiving aisle and draw the tug.")
                : GameText.Get("entry.step.return", "Return to the marked receiving aisle to draw the tug."));
        }

        private Vector2Int FindCover(Frame frame)
        {
            Vector2Int above = frame.Player + Vector2Int.up;
            if (!Blocked(above) && above != frame.Box && above != frame.Cart && System.Array.IndexOf(frame.Warning, above) < 0)
                return above;
            Vector2Int below = frame.Player + Vector2Int.down;
            if (!Blocked(below) && below != frame.Box && below != frame.Cart && System.Array.IndexOf(frame.Warning, below) < 0)
                return below;
            return frame.Player;
        }

        private void LateUpdate()
        {
            if (examMarker == null || !examMarker.gameObject.activeSelf)
                return;

            Vector3 world = floor.GetCellCenterWorld((Vector3Int)examTarget) + Vector3.up * 0.43f;
            var marker = examMarker.rectTransform;
            var parent = (RectTransform)marker.parent;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, roomCamera.WorldToScreenPoint(world), null, out Vector2 point))
                marker.anchoredPosition = point + Vector2.up * (3f + Mathf.Sin(Time.unscaledTime * 4f) * 3f);
        }

        private void RefreshHud()
        {
            instructions.text = mode switch
            {
                Mode.Aim => GameText.Ui("Aim with direction or mouse  •  F / click strike  •  Esc cancel"),
                Mode.PlaceTrap => GameText.Ui("Choose adjacent cell  •  F / click place  •  Esc cancel"),
                _ => GameText.Get("entry.controls", "WASD / arrows / keypad move  •  Space wait  •  F aim  •  E pick up  •  1 trap ({0})  •  Tab speed ({1})",
                    GameText.Ui(rules.HasTrap ? "ready" : "empty"), GameText.Ui(fast ? "Fast" : "Normal"))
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
            inspection.text = pointingAtCart ? GameText.Get("entry.tug", "Pallet tug  •  HP {0}/6  •  DEF 0  •  EVA 0%", rules.CartHealth) : "";
            if (pointingAtCart && target.HasTile((Vector3Int)rules.Cart))
                inspection.text += "  •  " + GameText.Get("field.hit", "Hit {0}%", 100);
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
