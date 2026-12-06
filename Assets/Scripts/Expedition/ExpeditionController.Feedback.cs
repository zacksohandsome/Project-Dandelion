using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Dandelion.Prototype;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionController
    {
        private const float TapeSubtitleSeconds = 1.1f;
        [Serializable]
        private sealed class AttackFeedback
        {
            public GameObject prefab;
            [Min(0f)] public float seconds = .2f;
            [Range(0f, 1f)] public float resultPoint = 1f;
        }

        private const string FeedbackPreference = "Dandelion.Expedition.FastFeedback";
        [SerializeField] private ItemListView logList;
        [SerializeField] private ExpeditionRecentLog recentLog;
        [SerializeField] private Text chainMultiplier;
        [SerializeField] private Image historyItemIcon;
        [SerializeField] private Vector2 logMenuSize = new(760f, 550f);
        [SerializeField, Min(0f)] private float floorArrivalPause = .45f;
        [SerializeField, Min(.01f)] private float stepSeconds = .10f;
        [SerializeField, Min(.01f)] private float chargeCellSeconds = .055f;
        [SerializeField] private SpriteRenderer enemyAttackEffect;
        [SerializeField] private AttackFeedback thrustFeedback = new();
        [SerializeField] private AttackFeedback sweepFeedback = new();
        [SerializeField] private AttackFeedback shoveFeedback = new();
        [SerializeField] private AttackFeedback impactFeedback = new();
        private Coroutine feedbackPlayback;
        private ExpeditionEvent[] turnFeedback;
        private int nextFeedback;
        private float attackEnds;
        private ExpeditionBoard feedbackBoard;
        private GameObject feedbackPulse;
        private bool fastFeedback;
        private float historyStart;

        private float CueSeconds => fastFeedback ? .045f : .15f;
        private float TravelScale => fastFeedback ? .4f : 1f;

        private void StartFeedback(ExpeditionBoard board, ExpeditionEvent[] events)
        {
            feedbackBoard = board;
            if (board != turns.Board)
            {
                mousePath.Clear();
                holdUntilReleased = true;
                acquiringDirection = false;
            }
            feedbackPlayback = StartCoroutine(PlayFeedback(board, events));
        }

        private IEnumerator PlayFeedback(ExpeditionBoard board, ExpeditionEvent[] events)
        {
            var motions = new List<(Transform Actor, Vector3 Origin, Vector3 Destination)>();
            var stepAreas = new List<RectInt>();
            for (int index = nextFeedback; index < events.Length; index++)
            {
                ExpeditionEvent entry = events[index];
                if (pendingSave && !CanPlayBeforeSave(entry))
                {
                    yield return WaitForTurnSave();
                    if (pendingSave)
                    {
                        PauseFeedbackForRetry();
                        yield break;
                    }
                }

                nextFeedback = index + 1;
                if (chainMultiplier != null && entry.multiplier > 1f)
                {
                    chainMultiplier.text = $"×{entry.multiplier:0.##}";
                    chainMultiplier.canvasRenderer.SetAlpha(1f);
                    chainMultiplier.gameObject.SetActive(true);
                }
                if (entry.warning != null)
                    board.PresentWarning(entry.actorIndex, entry.warning);
                if (entry.cue == RoomCue.Plate && tuning != null)
                    board.PresentSidePress(tuning.field.sidePressClosed);
                PlayCueSound(board, entry);
                if (entry.enemyBait is CargoKind bait)
                {
                    yield return PresentCabinetBait(board, entry, bait);
                    continue;
                }
                if (entry.enemyStrike || entry.enemySpecialArea != null)
                {
                    yield return PresentEnemyAttack(board, entry);
                    continue;
                }
                if (entry.attackVisual != ExpeditionAttackVisual.None)
                {
                    AttackFeedback effect = PlayerAttackFeedback(entry.attackVisual);
                    float motion = PresentActorMotion(board, entry, fastFeedback);
                    float resultDelay = PlayAttackEffect(board, entry, effect);
                    attackEnds = Time.unscaledTime + Mathf.Max(motion, fastFeedback ? 0f : effect.seconds);
                    if (resultDelay > 0f)
                        yield return new WaitForSecondsRealtime(resultDelay);
                    continue;
                }
                if (entry.travel != ExpeditionTravel.None)
                {
                    int last = pendingSave ? index : LastTravelEvent(board, events, index, stepAreas);
                    yield return PresentTravel(board, events, index, last, motions);
                    index = last;
                    nextFeedback = index + 1;
                    if (entry.travel == ExpeditionTravel.Contact)
                    {
                        if (board.Enemies[entry.actorIndex].kind == EnemyKind.GiantShawarma)
                            PlayEnemyAttackSound(EnemyKind.GiantShawarma);
                        float resultDelay = PlayAttackEffect(board, entry, impactFeedback);
                        if (resultDelay > 0f)
                            yield return new WaitForSecondsRealtime(resultDelay);
                    }
                    if (entry.travel != ExpeditionTravel.Crate)
                    {
                        if (entry.endsAttack && Time.unscaledTime < attackEnds)
                            yield return new WaitForSecondsRealtime(attackEnds - Time.unscaledTime);
                        continue;
                    }
                }
                if (entry.cue == RoomCue.Plate && index + 1 < events.Length &&
                    events[index + 1].cue == RoomCue.Damage && events[index + 1].cell == entry.cell)
                {
                    ExpeditionEvent hit = events[++index];
                    PlayCueSound(board, hit);
                    yield return PresentCue(board, hit);
                }
                else
                    yield return PresentCue(board, entry);
                if (entry.cue == RoomCue.Plate && tuning != null)
                    board.PresentSidePress(tuning.field.sidePressOpen);
                if (entry.endsAttack && Time.unscaledTime < attackEnds)
                    yield return new WaitForSecondsRealtime(attackEnds - Time.unscaledTime);
            }

            if (Time.unscaledTime < attackEnds)
                yield return new WaitForSecondsRealtime(attackEnds - Time.unscaledTime);
            if (pendingSave)
            {
                yield return WaitForTurnSave();
                if (pendingSave)
                {
                    PauseFeedbackForRetry();
                    yield break;
                }
            }

            if (board != turns.Board && floorArrivalPause > 0f)
                yield return new WaitForSecondsRealtime(floorArrivalPause);
            if (chainMultiplier != null && chainMultiplier.gameObject.activeSelf)
            {
                float fade = fastFeedback ? .08f : .22f;
                chainMultiplier.CrossFadeAlpha(0f, fade, true);
                yield return new WaitForSecondsRealtime(fade);
                chainMultiplier.gameObject.SetActive(false);
            }
            bool stoppedRoute = events.Length > 0 && StopMousePathForWarning();
            feedbackPlayback = null;
            feedbackBoard = null;
            turnFeedback = null;
            nextFeedback = 0;
            attackEnds = 0f;
            pendingPreviousBoard = null;
            FinishFieldTurn();
            if (stoppedRoute)
                ShowRouteWarning();
        }

        private static bool CanPlayBeforeSave(ExpeditionEvent entry) =>
            !entry.item.HasItem && !entry.defeated && entry.damage == 0 && !entry.playerHealth.HasValue &&
            (entry.attackVisual != ExpeditionAttackVisual.None || entry.returnStampCue ||
                (entry.actorIndex < 0 && entry.travel == ExpeditionTravel.Step && entry.arrival == null));

        // 保留未播放的事件，重試成功後從存檔確認前的停留點接續。
        private void PauseFeedbackForRetry()
        {
            feedbackPlayback = null;
            feedbackBoard = null;
            ShowTurnSaveFailure();
        }

        private AttackFeedback PlayerAttackFeedback(ExpeditionAttackVisual visual) => visual switch
        {
            ExpeditionAttackVisual.Thrust or ExpeditionAttackVisual.DualThrust => thrustFeedback,
            ExpeditionAttackVisual.Sweep => sweepFeedback,
            _ => shoveFeedback
        };

        private float PlayAttackEffect(ExpeditionBoard board, ExpeditionEvent entry, AttackFeedback effect)
        {
            GameObject custom = entry.attackGear is GearKind gear ? ItemCatalog.Current.AttackEffect(gear) : null;
            GameObject prefab = custom != null ? custom : effect.prefab;
            if (fastFeedback || prefab == null || effect.seconds <= 0f || !board.IsPresented(entry.cell))
                return 0f;
            float angle = Mathf.Atan2(-entry.direction.x, entry.direction.y) * Mathf.Rad2Deg;
            var instance = Instantiate(prefab, board.Center(entry.cell), Quaternion.Euler(0f, 0f, angle), board.transform);
            Destroy(instance, effect.seconds);
            if (entry.attackVisual == ExpeditionAttackVisual.DualThrust && custom == null)
            {
                GameObject opposite = Instantiate(prefab, board.Center(entry.cell),
                    Quaternion.Euler(0f, 0f, angle + 180f), board.transform);
                Destroy(opposite, effect.seconds);
            }
            return effect.seconds * effect.resultPoint;
        }

        private static int LastTravelEvent(ExpeditionBoard board, ExpeditionEvent[] events, int index, List<RectInt> stepAreas)
        {
            if (events[index].travel == ExpeditionTravel.Charge)
            {
                while (index + 1 < events.Length && ContinuesCharge(events[index], events[index + 1]))
                    index++;
            }
            else if (IsEnemyStep(events[index]))
            {
                stepAreas.Clear();
                stepAreas.Add(StepArea(board, events[index]));
                while (index + 1 < events.Length && IsEnemyStep(events[index + 1]))
                {
                    // A move into a cell vacated by another enemy must follow that enemy's move.
                    RectInt area = StepArea(board, events[index + 1]);
                    if (stepAreas.Exists(prior => prior.Overlaps(area)))
                        break;
                    stepAreas.Add(area);
                    index++;
                }
            }
            return index;
        }

        private IEnumerator PresentTravel(ExpeditionBoard board, ExpeditionEvent[] events, int first, int last,
            List<(Transform Actor, Vector3 Origin, Vector3 Destination)> motions)
        {
            motions.Clear();
            ExpeditionTravel travel = events[first].travel;
            bool charge = travel == ExpeditionTravel.Charge;
            if (charge && board.Enemies[events[first].actorIndex].kind == EnemyKind.GiantShawarma)
            {
                yield return PresentShawarmaCharge(board, events, first, last, motions);
                yield break;
            }
            for (int index = first; index <= last; index++)
            {
                ExpeditionEvent entry = events[index];
                if (MovesEnemy(entry))
                    board.ShowEnemyApproach(entry.actorIndex, entry.cell, entry.cell - entry.direction);
                if (!charge || index == first)
                    PresentActorMotion(board, entry, travel != ExpeditionTravel.Step && fastFeedback);
                if (!charge || index == last)
                    AddTravel(board, entry, motions);
            }
            float duration = TravelSeconds(travel) * (charge ? last - first + 1 : 1);
            if (motions.Exists(motion => motion.Actor.gameObject.activeInHierarchy))
                yield return Interpolate(motions, duration);
            else
                foreach (var motion in motions)
                    motion.Actor.position = motion.Destination;
            for (int index = charge ? last : first; index <= last; index++)
                FinishTravel(board, events[index]);
        }

        // 沙威瑪逐格播出突進，越過一格才留下油星。快速演出沿用同一條結算路徑。
        private IEnumerator PresentShawarmaCharge(ExpeditionBoard board, ExpeditionEvent[] events, int first, int last,
            List<(Transform Actor, Vector3 Origin, Vector3 Destination)> motions)
        {
            float seconds = TravelSeconds(ExpeditionTravel.Charge);
            Sprite oil = EnemyAttackSprite(EnemyKind.GiantShawarma);
            PresentActorMotion(board, events[first], fastFeedback);
            for (int index = first; index <= last; index++)
            {
                ExpeditionEvent step = events[index];
                board.ShowEnemyApproach(step.actorIndex, step.cell, step.cell - step.direction);
                motions.Clear();
                AddTravel(board, step, motions);
                if (motions.Exists(motion => motion.Actor.gameObject.activeInHierarchy))
                    yield return Interpolate(motions, seconds);
                else
                    foreach (var motion in motions)
                        motion.Actor.position = motion.Destination;
                FinishTravel(board, step);
                if (oil != null)
                    SpawnEnemyEffect(board, oil, step.cell, step.direction, .70f, fastFeedback ? .08f : .18f);
            }
        }

        private float TravelSeconds(ExpeditionTravel travel) => travel switch
        {
            ExpeditionTravel.Step => Mathf.Max(.01f, stepSeconds),
            ExpeditionTravel.Charge or ExpeditionTravel.Contact or ExpeditionTravel.Recoil => Mathf.Max(.01f, chargeCellSeconds) * TravelScale,
            _ => CueSeconds
        };

        private static bool IsEnemyStep(ExpeditionEvent entry) => entry.travel == ExpeditionTravel.Step && entry.actorIndex >= 0;

        private static bool MovesEnemy(ExpeditionEvent entry) =>
            entry.actorIndex >= 0 && (entry.travel is ExpeditionTravel.Step or ExpeditionTravel.Charge or ExpeditionTravel.Shove);

        private static RectInt StepArea(ExpeditionBoard board, ExpeditionEvent step)
        {
            Vector2Int origin = step.cell - step.direction;
            int size = board.Enemies[step.actorIndex].kind == EnemyKind.TestRobot ? 2 : 1;
            return new RectInt(Vector2Int.Min(origin, step.cell),
                Vector2Int.Max(origin, step.cell) - Vector2Int.Min(origin, step.cell) + Vector2Int.one * size);
        }

        private static bool ContinuesCharge(ExpeditionEvent current, ExpeditionEvent next) =>
            current.travel == ExpeditionTravel.Charge && next.travel == ExpeditionTravel.Charge &&
            current.actorIndex == next.actorIndex && next.cell - current.cell == current.direction;

        private void AddTravel(ExpeditionBoard board, ExpeditionEvent entry,
            List<(Transform Actor, Vector3 Origin, Vector3 Destination)> motions)
        {
            Transform actor = entry.travel == ExpeditionTravel.Crate ? board.CrateActor : ActorTransform(board, entry);
            Vector3 destination = entry.actorIndex < 0 ? board.Center(entry.cell) : board.EnemyCenter(entry.actorIndex, entry.cell);
            if (entry.travel == ExpeditionTravel.Contact)
                destination = Vector3.Lerp(board.EnemyCenter(entry.actorIndex, entry.cell - entry.direction), destination, .42f);
            if (MovesEnemy(entry) && actor.position == destination)
                return;
            motions.Add((actor, actor.position, destination));
        }

        private static IEnumerator Interpolate(List<(Transform Actor, Vector3 Origin, Vector3 Destination)> motions, float duration)
        {
            float start = Time.unscaledTime;
            float progress;
            do
            {
                yield return null;
                progress = Mathf.Clamp01((Time.unscaledTime - start) / duration);
                foreach (var motion in motions)
                    motion.Actor.position = Vector3.Lerp(motion.Origin, motion.Destination, progress);
            }
            while (progress < 1f);
        }

        private void FinishTravel(ExpeditionBoard board, ExpeditionEvent entry)
        {
            if (entry.arrival != null)
                board.PresentDiscovery(entry.arrival, lootBagMarker != null, turns.UsesSafeAreas);
            if (entry.travel == ExpeditionTravel.Crate)
                board.PresentCrateArrival(entry.cell);
            if (MovesEnemy(entry))
                board.PresentEnemyArrival(entry.actorIndex, entry.cell);
        }

        private void PlayCueSound(ExpeditionBoard board, ExpeditionEvent entry)
        {
            if (!entry.silent && entry.enemySpecialArea != null &&
                PlayEnemyAttackSound(board.Enemies[entry.actorIndex].kind))
                return;
            int index = (int)entry.cue;
            if (!entry.silent && roomAudio != null && index < roomClips.Length && roomClips[index] != null)
                roomAudio.PlayOneShot(roomClips[index], GamePreferences.EffectsVolume);
        }

        private bool PlayEnemyAttackSound(EnemyKind kind)
        {
            AudioClip clip = tuning == null ? null : tuning.ForEnemy(kind)?.attackSound;
            if (clip == null || roomAudio == null)
                return false;
            roomAudio.PlayOneShot(clip, GamePreferences.EffectsVolume);
            return true;
        }

        // 攻擊事件早於命中或迴避結果。快速演出同樣保留出手方向和實際作用格。
        private IEnumerator PresentEnemyAttack(ExpeditionBoard board, ExpeditionEvent entry)
        {
            EnemyKind kind = board.Enemies[entry.actorIndex].kind;
            bool seenSource = board.IsPresented(entry.enemyAttackOrigin);
            float timing = fastFeedback ? .045f : .095f;
            Sprite sprite = EnemyAttackSprite(kind);
            Vector2Int visualDirection = kind switch
            {
                EnemyKind.ReverseExitLight => -entry.direction,
                EnemyKind.FreezerKing => Vector2Int.up,
                _ => entry.direction
            };
            if (entry.enemyStrike)
            {
                Transform actor = ActorTransform(board, entry);
                Vector3 origin = actor.position;
                Vector3 approach = origin + (board.Center(entry.cell) - board.Center(entry.enemyAttackOrigin)) * .24f;
                if (seenSource)
                    yield return Interpolate(new List<(Transform, Vector3, Vector3)> { (actor, origin, approach) }, timing);
                PlayEnemyMeleeEffect(board, entry, timing);
                if (sprite != null)
                    SpawnEnemyEffect(board, sprite, entry.cell, entry.direction, .54f, timing * 2f);
                if (seenSource)
                    yield return Interpolate(new List<(Transform, Vector3, Vector3)> { (actor, approach, origin) }, timing);
                yield break;
            }

            board.PresentEnemyAppearance(entry.actorIndex, entry.motion, entry.direction);
            PresentActorMotion(board, entry, fastFeedback);
            if (sprite != null && seenSource)
            {
                SpriteRenderer source = SpawnEnemyEffect(board, sprite, entry.enemyAttackOrigin, visualDirection, .62f, timing * 2f);
                if (source != null && kind is (EnemyKind.JokeVendor or EnemyKind.SecondReturnCabinet) &&
                    board.IsPresented(entry.cell))
                    yield return Interpolate(new List<(Transform, Vector3, Vector3)>
                        { (source.transform, source.transform.position, board.Center(entry.cell)) }, timing);
                else
                    yield return new WaitForSecondsRealtime(timing);
            }

            bool visibleArea = false;
            if (sprite != null)
                foreach (Vector2Int cell in entry.enemySpecialArea)
                    visibleArea |= SpawnEnemyEffect(board, sprite, cell, visualDirection, .86f, timing * 2f) != null;
            else if (board.IsPresented(entry.cell))
                PlayEnemyMeleeEffect(board, entry, timing);

            if (entry.enemyTerrainIce != null)
            {
                if (kind == EnemyKind.SortingMainframe && entry.enemyTerrainConveyor.Length > 1)
                    yield return PresentConveyorReversal(board, entry, timing);
                board.PresentTerrain(entry.enemyTerrainIce, entry.enemyTerrainConveyor, entry.enemyTerrainReversed);
            }
            if (visibleArea)
                yield return new WaitForSecondsRealtime(timing);
        }

        // 誘餌演出沿實際落地的格子飛行，隨後才顯示該回合的地格預警。
        private IEnumerator PresentCabinetBait(ExpeditionBoard board, ExpeditionEvent entry, CargoKind kind)
        {
            if (!board.IsPresented(entry.cell))
                yield break;
            Sprite sprite = ItemCatalog.Current.Icon(kind);
            if (sprite == null)
                yield break;
            float timing = fastFeedback ? .055f : .13f;
            SpriteRenderer bait = SpawnEnemyEffect(board, sprite, entry.enemyAttackOrigin, Vector2Int.up, .56f, timing * 2f);
            if (bait == null)
                yield break;
            yield return Interpolate(new List<(Transform, Vector3, Vector3)>
                { (bait.transform, bait.transform.position, board.Center(entry.cell)) }, timing);
        }

        // 警示燈先跳向新方向，箭頭依新輸送方向分段翻轉，再播放已結算的位移。
        private IEnumerator PresentConveyorReversal(ExpeditionBoard board, ExpeditionEvent entry, float timing)
        {
            Vector2Int[] ordered = entry.enemyTerrainConveyor
                .OrderBy(cell => cell.x * entry.direction.x).ToArray();
            var flipped = new HashSet<Vector2Int>();
            int sectionSize = Mathf.CeilToInt(ordered.Length / 3f);
            for (int index = 0; index < ordered.Length; index += sectionSize)
            {
                for (int part = index; part < Mathf.Min(index + sectionSize, ordered.Length); part++)
                    flipped.Add(ordered[part]);
                board.PresentConveyor(ordered, entry.enemyTerrainReversed, flipped);
                if (flipped.Count < ordered.Length)
                    yield return new WaitForSecondsRealtime(timing / 2f);
            }
        }

        private Sprite EnemyAttackSprite(EnemyKind kind) => tuning == null ? null : tuning.ForEnemy(kind)?.attackSprite;

        private SpriteRenderer SpawnEnemyEffect(ExpeditionBoard board, Sprite sprite, Vector2Int cell, Vector2Int direction,
            float size, float seconds)
        {
            if (enemyAttackEffect == null || !board.IsPresented(cell))
                return null;
            float angle = Mathf.Atan2(-direction.x, direction.y) * Mathf.Rad2Deg;
            SpriteRenderer effect = Instantiate(enemyAttackEffect, board.Center(cell), Quaternion.Euler(0f, 0f, angle), board.transform);
            effect.sprite = sprite;
            effect.transform.localScale = Vector3.one * (size / Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y));
            Destroy(effect.gameObject, seconds);
            return effect;
        }

        private void PlayEnemyMeleeEffect(ExpeditionBoard board, ExpeditionEvent entry, float timing)
        {
            if (sweepFeedback.prefab == null || !board.IsPresented(entry.cell))
                return;
            float angle = Mathf.Atan2(-entry.direction.x, entry.direction.y) * Mathf.Rad2Deg;
            GameObject effect = Instantiate(sweepFeedback.prefab, board.Center(entry.cell), Quaternion.Euler(0f, 0f, angle), board.transform);
            Destroy(effect, timing * 2f);
        }

        private IEnumerator PresentCue(ExpeditionBoard board, ExpeditionEvent entry)
        {
            if (entry.cue == RoomCue.Trap && !entry.returnStampCue)
                board.PresentTrap(entry.cell, entry.item.HasItem);
            if (entry.actorIndex >= 0 && entry.motion is ActorMotion.Windup or ActorMotion.Recover)
                board.PresentEnemyAppearance(entry.actorIndex, entry.motion, entry.direction);
            if (entry.playerHealth is int health && fieldHud != null)
                fieldHud.PresentHealth(health, turns.State.HealthLimit);
            bool chain = entry.cue is RoomCue.Box or RoomCue.Switch or RoomCue.Plate or RoomCue.Trap or RoomCue.Gate || entry.multiplier > 1f;
            bool pulse = (chain || entry.damage > 0 || entry.cue is RoomCue.Evade or RoomCue.Miss or RoomCue.Status) && ShowPulse(board, entry);
            float motionSeconds = PresentActorMotion(board, entry, fastFeedback);
            float duration = pulse ? (entry.phrase.kind == JournalPhraseKind.ComplaintTapeLine ? TapeSubtitleSeconds : CueSeconds) :
                (fastFeedback ? .018f : .055f);
            if (entry.cue != RoomCue.Dash)
                yield return new WaitForSecondsRealtime(Mathf.Max(duration, motionSeconds));
            RemovePulse();
            if (entry.defeated)
            {
                ActorTransform(board, entry).gameObject.SetActive(false);
                board.PresentWarning(entry.actorIndex, Array.Empty<Vector2Int>());
            }
        }

        private Transform ActorTransform(ExpeditionBoard board, ExpeditionEvent entry) =>
            entry.actorIndex < 0 ? player : board.Enemies[entry.actorIndex].actor;

        private float PresentActorMotion(ExpeditionBoard board, ExpeditionEvent entry, bool fast)
        {
            if (entry.motion == ActorMotion.None)
                return 0f;
            ExpeditionActorMotion actor = ActorTransform(board, entry).GetComponentInChildren<ExpeditionActorMotion>();
            return actor == null ? 0f : actor.Present(entry.motion, entry.direction, fast);
        }

        private bool ShowPulse(ExpeditionBoard board, ExpeditionEvent entry)
        {
            if (worldCamera == null || fieldPanel != FieldPanel.None || map != null || cargoOpen || !board.IsPresented(entry.cell))
                return false;
            Vector3 screen = worldCamera.WorldToScreenPoint(board.Center(entry.cell));
            bool subtitle = entry.phrase.kind == JournalPhraseKind.ComplaintTapeLine;
            if (screen.x < 0 || screen.x > Screen.width || screen.y < 0 || screen.y > Screen.height ||
                (!subtitle && (screen.y < Screen.height * .15f || screen.y > Screen.height * .92f)))
                return false;
            Canvas canvas = guidance.GetComponentInParent<Canvas>();
            var canvasRect = (RectTransform)canvas.transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen,
                canvas.worldCamera, out Vector2 point))
                return false;

            feedbackPulse = new GameObject("Combat feedback", typeof(RectTransform), typeof(Text));
            var rect = (RectTransform)feedbackPulse.transform;
            rect.SetParent(canvas.transform, false);
            rect.anchoredPosition = point + Vector2.up * 20f;
            rect.sizeDelta = new Vector2(220f, 30f);
            if (subtitle)
            {
                // 靠近畫面邊緣的落點也要能讀完台詞。位置限制在 HUD 之間，文字可換行。
                float width = Mathf.Min(360f, canvasRect.rect.width * .9f);
                rect.sizeDelta = new Vector2(width, 60f);
                rect.anchoredPosition = new Vector2(
                    Mathf.Clamp(point.x, canvasRect.rect.xMin + width / 2f, canvasRect.rect.xMax - width / 2f),
                    Mathf.Clamp(point.y + 25f, canvasRect.rect.yMin + canvasRect.rect.height * .18f,
                        canvasRect.rect.yMin + canvasRect.rect.height * .87f));
            }
            Text text = feedbackPulse.GetComponent<Text>();
            text.font = guidance.font;
            text.fontSize = entry.damage > 0 ? 20 : 18;
            text.fontStyle = FontStyle.Bold;
            text.color = entry.damage > 0 ? new Color(1f, .60f, .40f) : new Color(.74f, .94f, .93f);
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.text = entry.damage > 0 ? $"−{entry.damage}" : entry.cue == RoomCue.Damage ? "" : entry.DisplayLabel;
            var outline = feedbackPulse.AddComponent<Outline>();
            outline.effectColor = new Color(.04f, .05f, .07f, .9f);
            outline.effectDistance = new Vector2(1.3f, -1.3f);
            return true;
        }

        private void RemovePulse()
        {
            if (feedbackPulse != null)
                Destroy(feedbackPulse);
            feedbackPulse = null;
        }

        private void ClearFeedback()
        {
            pickupContinuation = null;
            if (feedbackPlayback != null)
                StopCoroutine(feedbackPlayback);
            turnFeedback = null;
            pendingPreviousBoard = null;
            nextFeedback = 0;
            attackEnds = 0f;
            if (feedbackBoard != null && tuning != null)
                feedbackBoard.PresentSidePress(tuning.field.sidePressOpen);
            feedbackPlayback = null;
            feedbackBoard = null;
            RemovePulse();
            if (chainMultiplier != null)
                chainMultiplier.gameObject.SetActive(false);
        }

        private bool UpdateLogInput(Keyboard keyboard)
        {
            if (fieldPanel == FieldPanel.Log)
            {
                int step = GridKeyboard.MenuStep(keyboard);
                if (step != 0 && logList != null)
                    logList.ScrollRows(step);
                return true;
            }
            if (cargoOpen || map != null || aimed)
                return false;
            if (keyboard.f2Key.wasPressedThisFrame)
            {
                ToggleFeedbackSpeed();
                SetHistoryItemIcon(null);
                history.text = GameText.Get("field.feedback", "Combat feedback · {0}", GameText.Ui(fastFeedback ? "Fast" : "Normal"));
                return true;
            }
            if (!keyboard.lKey.wasPressedThisFrame)
                return false;
            ToggleCombatLog();
            return true;
        }

        private void ToggleCombatLog()
        {
            if (fieldPanel == FieldPanel.Log)
            {
                CloseFieldPanel();
                Refresh();
                return;
            }
            if (inMenu || pendingSave || feedbackBoard != null || cargoOpen || map != null || aimed ||
                fieldPanel != FieldPanel.None || DefeatInterruptsMenu)
                return;
            OpenCombatLog();
        }

        private void ToggleFeedbackSpeed()
        {
            fastFeedback = !fastFeedback;
            PlayerPrefs.SetInt(FeedbackPreference, fastFeedback ? 1 : 0);
            PlayerPrefs.Save();
        }

        private void OpenCombatLog()
        {
            OpenFieldPanel(FieldPanel.Log);
            if (evacuationPanel != null)
                evacuationPanel.Hide();
            if (logList != null)
                ((RectTransform)menu.transform).sizeDelta = logMenuSize;
            RenderLog();
            if (logList != null && logList.gameObject.activeSelf)
                logList.ScrollToLatest();
        }

        private void RenderLog()
        {
            List<ExpeditionEvent> log = turns.State.recentEvents;
            var text = new StringBuilder(GameText.Ui("Combat log") + "\n\n");
            int end = log?.Count ?? 0;
            if (logList != null && end > 0)
            {
                var rows = new ItemListView.Entry[end];
                ItemCatalog catalog = ItemCatalog.Current;
                for (int index = 0; index < end; index++)
                {
                    ExpeditionEvent entry = log[index];
                    rows[index] = new ItemListView.Entry(entry.Description,
                        GameText.Get("field.eventTurn", "Turn {0}", entry.turn), catalog == null ? null : entry.item.Icon(catalog));
                }
                menuText.text = "";
                logList.Show(GameText.Ui("Combat log"), rows, -1, null, false);
            }
            else
            {
                if (logList != null)
                    logList.Hide();
                if (end == 0)
                    text.Append(GameText.Ui("No events this dispatch."));
                for (int index = Mathf.Max(0, end - 6); index < end; index++)
                    text.AppendLine($"T{log[index].turn}   {log[index].Description}");
                menuText.text = text.ToString().TrimEnd();
            }
            guidance.text = GameText.Get("field.logControls", "W / ↑ older  •  S / ↓ newer  •  L / Esc close  •  Feedback {0}", GameText.Ui(fastFeedback ? "Fast" : "Normal"));
        }

        private void RefreshItemNotice(ExpeditionState state)
        {
            SetHistoryItemIcon(null);
            if (state.result != ExpeditionResult.Exploring || state.recentEvents == null)
                return;
            ExpeditionEvent entry = state.recentEvents.FindLast(e => e.turn == state.turn && e.item.HasItem);
            if (entry == null)
                return;
            history.text = entry.Description;
            ItemCatalog catalog = ItemCatalog.Current;
            if (catalog != null)
                SetHistoryItemIcon(entry.item.Icon(catalog));
        }

        private void SetHistoryItemIcon(Sprite sprite)
        {
            if (historyItemIcon == null)
                return;
            ItemCatalog.ShowIcon(historyItemIcon, sprite);
            Vector2 left = history.rectTransform.offsetMin;
            left.x = historyStart + (sprite != null ? historyItemIcon.rectTransform.rect.width + 7f : 0f);
            history.rectTransform.offsetMin = left;
        }
    }
}
