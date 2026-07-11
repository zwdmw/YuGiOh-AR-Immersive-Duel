using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using DG.Tweening;
using MDPro3.YGOSharp;
using MDPro3.YGOSharp.OCGWrapper.Enums;
using TMPro;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace MDPro3
{
    public enum QuestDuelVisualProfile
    {
        Native,
        MdproReplica
    }

    public enum DuelPresentationKind
    {
        CardMoved,
        CardSet,
        CardSummoned,
        CardActivated,
        ChainStacked,
        CardDestroyed,
        CardSentToGrave,
        CardBanished,
        AttackDeclared,
        AttackImpact,
        Damage,
        Recover,
        PhaseChanged
    }

    public enum DuelPresentationMoveKind
    {
        Generic,
        Draw,
        Set,
        ToField,
        ToHand,
        ToGrave,
        Banished,
        Destroyed,
        Released,
        Material,
        Overlay
    }

    public enum DuelPresentationSummonKind
    {
        Normal,
        Tribute,
        Flip,
        Special,
        Fusion,
        Synchro,
        Xyz,
        Link,
        Ritual,
        Pendulum
    }

    public enum DuelPresentationWeight
    {
        Light,
        Medium,
        Heavy,
        Finisher
    }

    public sealed class DuelPresentationEvent
    {
        public DuelPresentationKind Kind;
        public DuelPresentationMoveKind MoveKind;
        public DuelPresentationWeight Weight;
        public GameCard Card;
        public GameCard TargetCard;
        public GPS From;
        public GPS To;
        public int Controller;
        public int Value;
        public int RemainingLife;
        public int ChainIndex;
        public DuelPresentationSummonKind SummonKind;
        public bool Direct;
        public bool Final;
        public DuelPhase Phase;
        public uint Reason;
    }

    public static class DuelPresentationDirector
    {
        private const int PendingEventLimit = 32;
        private static readonly Queue<DuelPresentationEvent> pendingEvents = new Queue<DuelPresentationEvent>();
        private static Action<DuelPresentationEvent> eventRaised;

        public static event Action<DuelPresentationEvent> EventRaised
        {
            add => eventRaised += value;
            remove => eventRaised -= value;
        }

        public static void NotifyCardMoved(GameCard card, GPS from, GPS to, GameMessage message)
        {
            if (card == null || from == null || to == null)
                return;

            var moveKind = ResolveMoveKind(from, to, message);
            var weight = ResolveMoveWeight(card, from, to, moveKind);
            Raise(new DuelPresentationEvent
            {
                Kind = DuelPresentationKind.CardMoved,
                MoveKind = moveKind,
                Weight = weight,
                Card = card,
                From = CloneGps(from),
                To = CloneGps(to),
                Controller = (int)to.controller,
                Reason = to.reason
            });

            if ((to.reason & (uint)CardReason.DESTROY) > 0)
                NotifyCardDestroyed(card, weight, from, to);

            if ((to.location & (uint)CardLocation.Grave) > 0)
                NotifyCardSentToGrave(card, weight, from, to);
            else if ((to.location & (uint)CardLocation.Removed) > 0)
                NotifyCardBanished(card, weight, from, to);
        }

        public static void NotifyCardSet(GameCard card)
        {
            RaiseForCard(DuelPresentationKind.CardSet, card, DuelPresentationWeight.Medium);
        }

        public static void NotifyCardSummoned(GameCard card, bool special, bool strong, uint summonReason = 0)
        {
            if (card == null)
                return;

            Raise(new DuelPresentationEvent
            {
                Kind = DuelPresentationKind.CardSummoned,
                Weight = strong ? DuelPresentationWeight.Heavy : special ? DuelPresentationWeight.Medium : DuelPresentationWeight.Light,
                Card = card,
                Controller = card.p == null ? 0 : (int)card.p.controller,
                To = CloneGps(card.p),
                SummonKind = ResolveSummonKind(card, special, strong, summonReason),
                Reason = summonReason
            });
        }

        public static void NotifyCardFlipSummoned(GameCard card)
        {
            if (card == null)
                return;

            Raise(new DuelPresentationEvent
            {
                Kind = DuelPresentationKind.CardSummoned,
                Weight = DuelPresentationWeight.Light,
                Card = card,
                Controller = card.p == null ? 0 : (int)card.p.controller,
                To = CloneGps(card.p),
                SummonKind = DuelPresentationSummonKind.Flip
            });
        }

        public static void NotifyCardActivated(GameCard card, int chainIndex)
        {
            if (card == null)
                return;

            Raise(new DuelPresentationEvent
            {
                Kind = DuelPresentationKind.CardActivated,
                Weight = chainIndex >= 3 ? DuelPresentationWeight.Heavy : DuelPresentationWeight.Medium,
                Card = card,
                Controller = card.p == null ? 0 : (int)card.p.controller,
                ChainIndex = chainIndex
            });
        }

        public static void NotifyChainStacked(GameCard card, int chainIndex)
        {
            if (card == null)
                return;

            Raise(new DuelPresentationEvent
            {
                Kind = DuelPresentationKind.ChainStacked,
                Weight = chainIndex >= 3 ? DuelPresentationWeight.Heavy : DuelPresentationWeight.Medium,
                Card = card,
                Controller = card.p == null ? 0 : (int)card.p.controller,
                ChainIndex = chainIndex
            });
        }

        public static void NotifyAttackDeclared(GameCard attacker, GameCard target, bool direct, bool final)
        {
            if (attacker == null)
                return;

            Raise(new DuelPresentationEvent
            {
                Kind = DuelPresentationKind.AttackDeclared,
                Weight = final ? DuelPresentationWeight.Finisher : ResolveAttackWeight(attacker),
                Card = attacker,
                TargetCard = target,
                Controller = attacker.p == null ? 0 : (int)attacker.p.controller,
                Direct = direct,
                Final = final
            });
        }

        public static void NotifyAttackImpact(GameCard attacker, GameCard target, bool direct, bool final)
        {
            if (attacker == null)
                return;

            Raise(new DuelPresentationEvent
            {
                Kind = DuelPresentationKind.AttackImpact,
                Weight = final ? DuelPresentationWeight.Finisher : ResolveAttackWeight(attacker),
                Card = attacker,
                TargetCard = target,
                Controller = attacker.p == null ? 0 : (int)attacker.p.controller,
                Direct = direct,
                Final = final
            });
        }

        public static void NotifyDamage(int player, int value, int remainingLife, bool final)
        {
            Raise(new DuelPresentationEvent
            {
                Kind = DuelPresentationKind.Damage,
                Weight = final ? DuelPresentationWeight.Finisher : value >= 2000 ? DuelPresentationWeight.Heavy : DuelPresentationWeight.Medium,
                Controller = player,
                Value = value,
                RemainingLife = remainingLife,
                Final = final
            });
        }

        public static void NotifyRecover(int player, int value)
        {
            Raise(new DuelPresentationEvent
            {
                Kind = DuelPresentationKind.Recover,
                Weight = value >= 2000 ? DuelPresentationWeight.Medium : DuelPresentationWeight.Light,
                Controller = player,
                Value = value
            });
        }

        public static void NotifyPhaseChanged(int player, DuelPhase phase)
        {
            Raise(new DuelPresentationEvent
            {
                Kind = DuelPresentationKind.PhaseChanged,
                Weight = phase == DuelPhase.BattleStart || phase == DuelPhase.Battle ? DuelPresentationWeight.Medium : DuelPresentationWeight.Light,
                Controller = player,
                Phase = phase
            });
        }

        private static void NotifyCardDestroyed(GameCard card, DuelPresentationWeight weight, GPS from, GPS to)
        {
            Raise(new DuelPresentationEvent
            {
                Kind = DuelPresentationKind.CardDestroyed,
                MoveKind = DuelPresentationMoveKind.Destroyed,
                Weight = weight < DuelPresentationWeight.Heavy ? DuelPresentationWeight.Heavy : weight,
                Card = card,
                From = CloneGps(from),
                To = CloneGps(to),
                Controller = to == null ? 0 : (int)to.controller,
                Reason = to == null ? 0 : to.reason
            });
        }

        private static void NotifyCardSentToGrave(GameCard card, DuelPresentationWeight weight, GPS from, GPS to)
        {
            Raise(new DuelPresentationEvent
            {
                Kind = DuelPresentationKind.CardSentToGrave,
                MoveKind = DuelPresentationMoveKind.ToGrave,
                Weight = weight,
                Card = card,
                From = CloneGps(from),
                To = CloneGps(to),
                Controller = to == null ? 0 : (int)to.controller,
                Reason = to == null ? 0 : to.reason
            });
        }

        private static void NotifyCardBanished(GameCard card, DuelPresentationWeight weight, GPS from, GPS to)
        {
            Raise(new DuelPresentationEvent
            {
                Kind = DuelPresentationKind.CardBanished,
                MoveKind = DuelPresentationMoveKind.Banished,
                Weight = weight < DuelPresentationWeight.Medium ? DuelPresentationWeight.Medium : weight,
                Card = card,
                From = CloneGps(from),
                To = CloneGps(to),
                Controller = to == null ? 0 : (int)to.controller,
                Reason = to == null ? 0 : to.reason
            });
        }

        private static void RaiseForCard(DuelPresentationKind kind, GameCard card, DuelPresentationWeight weight)
        {
            if (card == null)
                return;

            Raise(new DuelPresentationEvent
            {
                Kind = kind,
                Weight = weight,
                Card = card,
                Controller = card.p == null ? 0 : (int)card.p.controller,
                To = CloneGps(card.p)
            });
        }

        private static DuelPresentationMoveKind ResolveMoveKind(GPS from, GPS to, GameMessage message)
        {
            if ((to.reason & (uint)CardReason.DESTROY) > 0)
                return DuelPresentationMoveKind.Destroyed;
            if ((to.reason & (uint)CardReason.RELEASE) > 0)
                return DuelPresentationMoveKind.Released;
            if ((to.reason & (uint)CardReason.MATERIAL) > 0)
                return DuelPresentationMoveKind.Material;
            if ((to.location & (uint)CardLocation.Grave) > 0)
                return DuelPresentationMoveKind.ToGrave;
            if ((to.location & (uint)CardLocation.Removed) > 0)
                return DuelPresentationMoveKind.Banished;
            if ((to.location & (uint)CardLocation.Overlay) > 0)
                return DuelPresentationMoveKind.Overlay;
            if ((from.location & (uint)CardLocation.Deck) > 0 && (to.location & (uint)CardLocation.Hand) > 0)
                return DuelPresentationMoveKind.Draw;
            if (message == GameMessage.Draw)
                return DuelPresentationMoveKind.Draw;
            if ((to.location & (uint)CardLocation.Hand) > 0)
                return DuelPresentationMoveKind.ToHand;
            if ((to.location & (uint)CardLocation.Onfield) > 0)
                return DuelPresentationMoveKind.ToField;
            return DuelPresentationMoveKind.Generic;
        }

        private static DuelPresentationWeight ResolveMoveWeight(GameCard card, GPS from, GPS to, DuelPresentationMoveKind moveKind)
        {
            switch (moveKind)
            {
                case DuelPresentationMoveKind.Destroyed:
                case DuelPresentationMoveKind.Banished:
                    return DuelPresentationWeight.Heavy;
                case DuelPresentationMoveKind.ToGrave:
                case DuelPresentationMoveKind.Released:
                case DuelPresentationMoveKind.Material:
                case DuelPresentationMoveKind.ToField:
                    return DuelPresentationWeight.Medium;
                case DuelPresentationMoveKind.Draw:
                case DuelPresentationMoveKind.ToHand:
                    return DuelPresentationWeight.Light;
            }

            var data = card == null ? null : card.GetData();
            if (data != null && data.HasType(CardType.Monster) && GameCard.NeedStrongSummon(data))
                return DuelPresentationWeight.Heavy;
            return DuelPresentationWeight.Light;
        }

        private static DuelPresentationWeight ResolveAttackWeight(GameCard card)
        {
            var data = card == null ? null : card.GetData();
            if (data == null)
                return DuelPresentationWeight.Medium;
            if (data.Attack >= 3000)
                return DuelPresentationWeight.Heavy;
            return DuelPresentationWeight.Medium;
        }

        private static DuelPresentationSummonKind ResolveSummonKind(GameCard card, bool special, bool strong, uint summonReason)
        {
            var data = card == null ? null : card.GetData();
            if ((summonReason & (uint)CardReason.Link) > 0 || (data != null && data.HasType(CardType.Link)))
                return DuelPresentationSummonKind.Link;
            if ((summonReason & (uint)CardReason.Fusion) > 0 || (data != null && data.HasType(CardType.Fusion)))
                return DuelPresentationSummonKind.Fusion;
            if ((summonReason & (uint)CardReason.Synchro) > 0 || (data != null && data.HasType(CardType.Synchro)))
                return DuelPresentationSummonKind.Synchro;
            if ((summonReason & (uint)CardReason.Xyz) > 0 || (data != null && data.HasType(CardType.Xyz)))
                return DuelPresentationSummonKind.Xyz;
            if ((summonReason & (uint)CardReason.Ritual) > 0 || (data != null && data.HasType(CardType.Ritual)))
                return DuelPresentationSummonKind.Ritual;
            if ((summonReason & (uint)CardReason.Pendulum) > 0)
                return DuelPresentationSummonKind.Pendulum;
            if (!special && strong)
                return DuelPresentationSummonKind.Tribute;
            return special ? DuelPresentationSummonKind.Special : DuelPresentationSummonKind.Normal;
        }

        private static GPS CloneGps(GPS value)
        {
            if (value == null)
                return null;

            return new GPS
            {
                controller = value.controller,
                location = value.location,
                sequence = value.sequence,
                position = value.position,
                reason = value.reason
            };
        }

        private static void Raise(DuelPresentationEvent evt)
        {
            var handler = eventRaised;
            if (evt == null)
                return;

            LogFixtureEvent(evt);
            if (handler == null)
            {
                EnqueuePendingEvent(evt);
                return;
            }

            foreach (Action<DuelPresentationEvent> subscriber in handler.GetInvocationList())
            {
                try
                {
                    subscriber(evt);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Duel presentation subscriber failed: " + ex.Message);
                }
            }
        }

        internal static void Defer(DuelPresentationEvent evt)
        {
            EnqueuePendingEvent(evt);
        }

        private static void EnqueuePendingEvent(DuelPresentationEvent evt)
        {
            if (evt == null)
                return;
            while (pendingEvents.Count >= PendingEventLimit)
                pendingEvents.Dequeue();
            pendingEvents.Enqueue(evt);
        }

        internal static void FlushPendingEvents()
        {
            var subscriber = eventRaised;
            if (subscriber == null || pendingEvents.Count == 0)
                return;

            while (pendingEvents.Count > 0)
            {
                var pending = pendingEvents.Dequeue();
                try
                {
                    subscriber(pending);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("Pending duel presentation event failed: " + exception.Message);
                }
            }
        }

        private static void LogFixtureEvent(DuelPresentationEvent evt)
        {
            if (!QuestRuntimeDebugSettings.EventLog && !QuestRuntimeDebugSettings.VerboseDiagnostics)
                return;

            Debug.LogFormat(
                "Quest fixture event: kind={0}, card={1}, target={2}, controller={3}, summon={4}, move={5}, value={6}, chain={7}, direct={8}, final={9}, from={10}, to={11}, phase={12}, reason=0x{13:X8}",
                evt.Kind,
                FormatCardDebugIdentity(evt.Card),
                FormatCardDebugIdentity(evt.TargetCard),
                evt.Controller,
                evt.SummonKind,
                evt.MoveKind,
                evt.Value,
                evt.ChainIndex,
                evt.Direct,
                evt.Final,
                FormatGpsDebugIdentity(evt.From),
                FormatGpsDebugIdentity(evt.To),
                evt.Phase,
                evt.Reason);
        }

        private static string FormatCardDebugIdentity(GameCard card)
        {
            if (card == null)
                return "none";

            var data = card.GetData();
            var gps = card.p;
            return (data == null ? 0 : data.Id)
                + "@"
                + (gps == null ? 0u : gps.location)
                + ":"
                + (gps == null ? 0u : gps.sequence)
                + "/"
                + (gps == null ? 0u : gps.controller);
        }

        private static string FormatGpsDebugIdentity(GPS gps)
        {
            if (gps == null)
                return "none";

            return gps.location
                + ":"
                + gps.sequence
                + "/"
                + gps.controller
                + ":pos="
                + gps.position;
        }
    }

    public sealed class QuestDuelWorldPresenter : MonoBehaviour
    {
        private enum QuestCardInteractionState
        {
            None,
            Actionable,
            SelectionTarget
        }

        private const int FallbackQuestOverlayLayer = 24;
        private const float CardWidth = 5.05f;
        private const float CardHeight = 7.12f;
        private const float CardThickness = 0.14f;
        private const float TableCardY = 0.52f;
        private const float HandCardY = 11.1f;
        private const float PlayerHandBaseZ = -45.6f;
        private const float OpponentHandBaseZ = 38.2f;
        private const float HandCardBaseSpacing = 5.95f;
        private const float HandCardMinSpacing = 3.92f;
        private const float HandCardFanDepth = 0.95f;
        private const float HandCardFanYaw = 6.2f;
        private const float HandCardMaxFanYaw = 38f;
        private const float HandCardFanRoll = 1.55f;
        private const float HandCardFloatAmplitude = 0.22f;
        private const float HandCardCenterLift = 0.42f;
        private const float HandCardEdgeDrop = 0.18f;
        private const float HandCardCenterScale = 1.07f;
        private const float HandCardEdgeScale = 0.96f;
        private const float HandCardHoverScale = 0.06f;
        private const float HandAccentBaseWidth = CardWidth * 0.82f;
        private const float HandAccentBaseDepth = 0.18f;
        private const float HandAccentZ = -CardHeight * 0.49f;
        private const float ExtraActionCardY = 7.2f;
        private const float ExtraActionCardSpacing = 5.85f;
        private const float ExtraActionCardLift = 0.46f;
        private const float ExtraActionButtonScale = 0.55f;
        private const float ExtraActionButtonWidth = 5.2f;
        private const float ExtraActionButtonHeight = 1.28f;
        private const float PileCardY = 0.5f;
        private const float PortraitHeight = 26f;
        private const float PortraitMaxWidth = 18f;
        private const float CardInfoPortraitTopPadding = 1.15f;
        private const float CardInfoBackrowPortraitTopPadding = 1.45f;
        private const float PowerLabelY = CardThickness + 2.42f;
        private const float PowerLabelCameraSideOffset = CardHeight * 0.5f + 1.18f;
        private const float PowerLabelPortraitAvoidanceFactor = 0.18f;
        private const float PowerLabelPortraitAvoidancePadding = 0.76f;
        private const float PowerLabelScale = 0.68f;
        private const float PowerLabelPortraitScale = 0.72f;
        private const float PowerLabelPortraitTopGap = 0.86f;
        private const float PowerLabelPortraitForwardOffset = 0.86f;
        private const float PowerLabelBackplateWidth = 7.45f;
        private const float PowerLabelBackplateHeight = 3.72f;
        private const float PortraitBaseY = PowerLabelY + PowerLabelBackplateHeight * PowerLabelScale * 0.5f + 1.08f;
        private const int PortraitRenderQueueOffset = -28;
        private const int PowerLabelBackplateRenderQueueOffset = 70;
        private const int TextOverlayRenderQueueOffset = 86;
        private const float InteractionLabelY = CardThickness + 1.95f;
        private const float InteractionLabelZ = 4.92f;
        private const float InteractionLabelScale = 0.62f;
        private const float InteractionLabelPortraitScale = 0.72f;
        private const float InteractionLabelPortraitTopGap = 4.65f;
        private const float ActionMarkerBaseWidth = CardWidth * 0.58f;
        private const float ActionMarkerBaseDepth = 0.20f;
        private const float ActionMarkerZ = CardHeight * 0.5f + 0.14f;
        private const float ActionableCardLift = 0.64f;
        private const float SelectionTargetCardLift = 1.62f;
        private const float HoveredCardLift = 0.36f;
        private const float ActionableCardBob = 0.12f;
        private const float SelectionTargetCardBob = 0.34f;
        private const float QuestBoardScaleX = 1.38f;
        private const float QuestBoardScaleZ = 1.34f;
        // Match the full-size mate viewer presentation instead of rendering mates as table props.
        private const float QuestMateNearHeight = 30f;
        private const float QuestMateFarHeight = 30f;
        private static readonly Vector3 QuestMateNearLocalPosition = new Vector3(27f, 0f, 3f);
        private static readonly Vector3 QuestMateFarLocalPosition = new Vector3(-27f, 0f, -8f);
        private static readonly Vector3 QuestMateLookTarget = new Vector3(0f, 4f, 0f);
        private const string QuestMateNearAnchor = nameof(QuestMateNearAnchor);
        private const string QuestMateFarAnchor = nameof(QuestMateFarAnchor);
        private const float ProxyDiagnosticsInterval = 3f;
        private const float LegacySuppressionRescanInterval = 0.5f;
        private static bool QuestVerboseProxyDiagnostics => QuestRuntimeDebugSettings.VerboseDiagnostics;
        private static bool QuestAutoDebugCapture => QuestRuntimeDebugSettings.AutoCapture;
        private const int MaxPresentationTransients = 56;
        private const int MaxAutomaticDebugCaptures = 6;
        private const float SelectionGuideSourceHoldSeconds = 8f;
        private const int SelectionGuideCircleSegments = 56;
        private const float SelectionGuideBadgeScale = 0.44f;
        private const float SelectionGuideBadgeWidth = 7.6f;
        private const float SelectionGuideBadgeHeight = 2.35f;
        private const float SelectionGuideBadgeYOffset = 2.1f;
        private const float SelectionGuideRingBaseWidth = 0.18f;
        private const float SelectionGuideRingPulseWidth = 0.085f;
        private const float SelectionGuideRingPulseRadius = 0.20f;
        private const int ChainGuideArcSegments = 18;
        private const int ChainGuideMaxCards = 5;
        private const float ChainGuideTargetSpacing = 6.1f;
        private const float ChainGuideBadgeScale = 0.46f;
        private const float ChainGuideBadgeWidth = 6.4f;
        private const float ChainGuideBadgeHeight = 2.15f;
        private const float ChainGuideBadgeYOffset = 2.45f;
        private const float AttackPortraitLungeDistance = 5.8f;
        private const float DirectAttackPortraitLungeDistance = 7.2f;
        private const float AttackProjectileHeight = 1.35f;
        private const float AttackImpactHeight = 1.15f;
        private const int AttackReticleSegments = 48;
        private const float AttackProjectileTrailTime = 0.28f;
        private const int SummonCircleSegments = 72;
        private const int SummonHelixSegments = 88;
        private const int SummonArcSegments = 40;
        private const float SummonSignatureBaseDuration = 0.92f;
        private const float SummonDuplicateWindow = 0.42f;
        private const string PreferredCardBackRelativePath = "texture/duel/opponent.jpg";
        private static readonly Vector3 ChainGuidePanelLocalCenter = new Vector3(0f, 22.5f, -42f);

        private Camera xrCamera;
        private Transform worldAnchor;
        private QuestDuelVisualProfile visualProfile;
        private Transform proxyRoot;
        private Transform nearMateAnchor;
        private Transform farMateAnchor;
        private QuestMate3DProxy questNearMate;
        private QuestMate3DProxy questFarMate;
        private int questNearMateCode = int.MinValue;
        private int questFarMateCode = int.MinValue;
        private bool questNearMateLoading;
        private bool questFarMateLoading;
        private Transform pileRoot;
        private Transform presentationRoot;
        private Material cardBackMaterial;
        private Material cardSideMaterial;
        private Material placeholderFaceMaterial;
        private Material highlightMaterial;
        private Material actionHighlightMaterial;
        private Material targetHighlightMaterial;
        private Material handAccentMaterial;
        private Material powerLabelBackplateMaterial;
        private Material pileFaceMaterial;
        private Material portraitMaterial;
        private static Texture2D fallbackCardBackTexture;
        private static Texture2D preferredCardBackTexture;
        private static Mesh sharedQuadMesh;
        private readonly Dictionary<GameCard, QuestCardProxy> cardProxies = new Dictionary<GameCard, QuestCardProxy>();
        private readonly Dictionary<GameCard, Tween> cardMoveTweens = new Dictionary<GameCard, Tween>();
        private readonly Dictionary<string, QuestPileProxy> pileProxies = new Dictionary<string, QuestPileProxy>();
        private readonly List<PresentationTransient> presentationTransients = new List<PresentationTransient>();
        private readonly List<Tween> pendingPresentationTweens = new List<Tween>();
        private readonly Dictionary<string, float> recentSummonPresentations = new Dictionary<string, float>();
        private readonly List<GameCard> visibleCards = new List<GameCard>();
        private readonly List<GameCard> staleCards = new List<GameCard>();
        private readonly List<GameObject> selectionGuideObjects = new List<GameObject>();
        private readonly List<Material> selectionGuideMaterials = new List<Material>();
        private readonly List<SelectionGuideRing> selectionGuideRings = new List<SelectionGuideRing>();
        private readonly List<SelectionGuideBadge> selectionGuideBadges = new List<SelectionGuideBadge>();
        private readonly List<SelectionGuideArc> selectionGuideArcs = new List<SelectionGuideArc>();
        private readonly List<GameObject> chainGuideObjects = new List<GameObject>();
        private readonly List<Material> chainGuideMaterials = new List<Material>();
        private readonly List<ChainGuideArc> chainGuideArcs = new List<ChainGuideArc>();
        private readonly List<ChainGuideBadge> chainGuideBadges = new List<ChainGuideBadge>();
        private GameCard hoveredCard;
        private GameCard selectionSourceCard;
        private string selectionGuideSignature;
        private string chainGuideSignature;
        private float selectionSourceValidUntil;
        private float lastDiagnosticsTime;
        private float lastDebugCaptureTime;
        private int automaticDebugCaptureCount;
        private float lastPresentationEventLogTime;
        private int suppressedPresentationEventLogCount;
        private int hiddenLegacyRendererCount;
        private int disabledLegacyColliderCount;
        private bool legacySuppressionLogged;
        private Transform lastSuppressedLegacyDuelContainer;
        private float nextLegacySuppressionScanTime;
        private readonly List<Renderer> cachedLegacyRenderers = new List<Renderer>();
        private readonly List<Collider> cachedLegacyColliders = new List<Collider>();
        private readonly List<Canvas> cachedLegacyCanvases = new List<Canvas>();

        public void Configure(Camera camera, Transform anchor, QuestDuelVisualProfile profile)
        {
            xrCamera = camera;
            worldAnchor = anchor;
            if (visualProfile != profile)
            {
                visualProfile = profile;
                ClearPresentationTransients();
                ClearSelectionGuides();
                ClearChainGuides();
                DestroyAllProxies();
                DestroyPresenterMaterials();
            }
            EnsureRoot();
            DuelPresentationDirector.FlushPendingEvents();
        }

        public void SetVisible(bool visible)
        {
            if (proxyRoot != null && proxyRoot.gameObject.activeSelf != visible)
                proxyRoot.gameObject.SetActive(visible);
        }

        private void OnEnable()
        {
            QuestRuntimeDebugSettings.Initialize();
            DuelPresentationDirector.EventRaised += HandleDuelPresentationEvent;
        }

        private void OnDisable()
        {
            DuelPresentationDirector.EventRaised -= HandleDuelPresentationEvent;
            KillPendingPresentationTweens();
            ClearPresentationTransients();
            ClearSelectionGuides();
            ClearChainGuides();
        }

        private void OnDestroy()
        {
            DestroyQuestDuelMates();
            ClearChainGuides();
            DestroyAllProxies();
            DestroyPresenterMaterials();
        }

        public void Sync(Transform legacyDuelContainer)
        {
            EnsureRoot();
            if (proxyRoot == null)
                return;

            var core = Program.instance == null ? null : Program.instance.ocgcore;
            SuppressNonDuelMateInstances(core);
            SyncQuestMates(core);
            SuppressLegacyDuelContainer(legacyDuelContainer);
            if (core == null || core.cards == null)
            {
                HideAllProxies();
                ClearSelectionGuides();
                ClearChainGuides();
                return;
            }

            visibleCards.Clear();
            foreach (var card in core.cards)
            {
                if (IsQuestVisibleCard(card))
                    visibleCards.Add(card);
            }

            foreach (var card in visibleCards)
            {
                var proxy = EnsureCardProxy(card);
                UpdateCardProxy(proxy, card);
            }

            RemoveStaleCardProxies();
            UpdatePileProxies(core);
            UpdateFieldSelectionGuides(core);
            UpdateChainGuides(core);
            LogDiagnostics(core, legacyDuelContainer);
            CaptureDebugFrameIfUseful();
        }

        public bool TryResolveCard(GameObject hitObject, out GameCard card)
        {
            card = null;
            if (hitObject == null)
                return false;

            var hit = hitObject.GetComponent<QuestCardProxyHit>()
                ?? hitObject.GetComponentInParent<QuestCardProxyHit>()
                ?? hitObject.GetComponentInChildren<QuestCardProxyHit>();
            if (hit == null || hit.Card == null)
                return false;

            card = hit.Card;
            return true;
        }

        public void SetHoveredCard(GameCard card)
        {
            hoveredCard = card;
        }

        public void SetSelectionSourceCard(GameCard card)
        {
            selectionSourceCard = card;
            selectionSourceValidUntil = card == null ? 0f : Time.unscaledTime + SelectionGuideSourceHoldSeconds;
            selectionGuideSignature = null;
        }

        public void ShowCardNotice(GameCard card, string content)
        {
            if (string.IsNullOrEmpty(content) || worldAnchor == null)
                return;

            EnsureRoot();
            if (presentationRoot == null || proxyRoot == null || !proxyRoot.gameObject.activeInHierarchy)
                return;

            var position = ResolveCardWorldPoint(card);
            var color = new Color(1f, 0.78f, 0.26f, 1f);
            PlayFloatingText(position + Vector3.up * 0.48f, content, color, DuelPresentationWeight.Light);
            PlayPulseAt(position, new Color(1f, 0.62f, 0.18f, 0.44f), DuelPresentationWeight.Light, 0.72f);
        }

        public bool TryGetCardWorldBounds(GameCard card, out Bounds bounds)
        {
            bounds = default;
            if (card == null)
                return false;

            if (!cardProxies.TryGetValue(card, out var proxy) || proxy == null || proxy.Root == null)
                return false;
            if (!proxy.Root.activeInHierarchy)
                return false;

            return TryCollectWorldBounds(proxy.Root, out bounds);
        }

        public bool TryGetCardInfoBounds(GameCard card, out Bounds bounds)
        {
            bounds = default;
            if (card == null)
                return false;

            if (!cardProxies.TryGetValue(card, out var proxy) || proxy == null || proxy.Root == null || proxy.Transform == null)
                return false;
            if (!proxy.Root.activeInHierarchy)
                return false;

            var scale = proxy.Transform.lossyScale;
            var scaleX = Mathf.Max(Mathf.Abs(scale.x), 0.001f);
            var scaleY = Mathf.Max(Mathf.Abs(scale.y), 0.001f);
            var scaleZ = Mathf.Max(Mathf.Abs(scale.z), 0.001f);
            var thickness = Mathf.Max(CardThickness * scaleY * 2.2f, 0.35f);
            var size = new Vector3(CardWidth * scaleX, thickness, CardHeight * scaleZ);
            var center = proxy.Transform.position + Vector3.up * (thickness * 0.35f);
            bounds = new Bounds(center, size);
            ApplyCardInfoVerticalClearance(card, proxy, ref bounds);
            return true;
        }

        private void ApplyCardInfoVerticalClearance(GameCard card, QuestCardProxy proxy, ref Bounds bounds)
        {
            if (card == null || card.p == null)
                return;

            var location = card.p.location;
            if ((location & (uint)CardLocation.Onfield) == 0)
                return;

            var top = bounds.max.y;
            if (TryGetPortraitTop(proxy, out var ownPortraitTop))
                top = Mathf.Max(top, ownPortraitTop + CardInfoPortraitTopPadding);
            else if (TryGetRelevantFrontrowPortraitTop(card, bounds.center, out var fieldPortraitTop)
                && (location & (uint)CardLocation.SpellZone) > 0)
                top = Mathf.Max(top, fieldPortraitTop + CardInfoBackrowPortraitTopPadding);

            if (top <= bounds.max.y)
                return;

            var min = bounds.min;
            var max = bounds.max;
            max.y = top;
            bounds.SetMinMax(min, max);
        }

        private static bool TryGetPortraitTop(QuestCardProxy proxy, out float top)
        {
            top = 0f;
            if (proxy == null || proxy.Portrait == null || proxy.PortraitRenderer == null)
                return false;
            if (!proxy.Portrait.activeInHierarchy || !proxy.PortraitRenderer.enabled)
                return false;

            top = proxy.PortraitRenderer.bounds.max.y;
            return true;
        }

        private bool TryGetRelevantFrontrowPortraitTop(GameCard card, Vector3 anchor, out float top)
        {
            top = 0f;
            if (card == null || card.p == null)
                return false;

            var found = false;
            foreach (var proxy in cardProxies.Values)
            {
                if (proxy == null || proxy.Card == null || proxy.Card.p == null)
                    continue;
                if (proxy.Card.p.controller != card.p.controller)
                    continue;
                if ((proxy.Card.p.location & (uint)CardLocation.MonsterZone) == 0)
                    continue;
                if (Mathf.Abs(proxy.Transform.position.x - anchor.x) > CardWidth * 1.65f)
                    continue;
                if (!TryGetPortraitTop(proxy, out var candidate))
                    continue;

                top = found ? Mathf.Max(top, candidate) : candidate;
                found = true;
            }

            return found;
        }

        public bool TryGetCardActionAnchor(GameCard card, out Vector3 anchor, out float radius)
        {
            anchor = default;
            radius = 0f;
            if (card == null)
                return false;

            if (!cardProxies.TryGetValue(card, out var proxy) || proxy == null || proxy.Root == null)
                return false;
            if (!proxy.Root.activeInHierarchy)
                return false;

            var scale = Mathf.Max(
                Mathf.Abs(proxy.Transform.lossyScale.x),
                Mathf.Abs(proxy.Transform.lossyScale.y),
                Mathf.Abs(proxy.Transform.lossyScale.z),
                0.001f);
            anchor = proxy.Transform.position + Vector3.up * Mathf.Max(0.85f, scale * 1.08f);
            radius = Mathf.Max(CardWidth, CardHeight) * 0.5f * scale;
            return true;
        }

        public bool TryResolvePile(GameObject hitObject, out uint controller, out CardLocation location)
        {
            controller = 0;
            location = CardLocation.Unknown;
            if (hitObject == null)
                return false;

            var hit = hitObject.GetComponent<QuestPileProxyHit>()
                ?? hitObject.GetComponentInParent<QuestPileProxyHit>()
                ?? hitObject.GetComponentInChildren<QuestPileProxyHit>();
            if (hit == null)
                return false;

            controller = hit.Controller;
            location = hit.Location;
            return true;
        }

        private void UpdateFieldSelectionGuides(OcgCore core)
        {
            if (core == null || core.places == null || presentationRoot == null)
            {
                ClearSelectionGuides();
                return;
            }

            var targets = new List<GameCard>();
            foreach (var place in core.places)
            {
                if (place == null || !place.cardSelecting || place.cookieCard == null)
                    continue;
                if (!cardProxies.ContainsKey(place.cookieCard))
                    continue;
                if (!targets.Contains(place.cookieCard))
                    targets.Add(place.cookieCard);
            }

            if (targets.Count == 0)
            {
                ClearSelectionGuides();
                if (Time.unscaledTime > selectionSourceValidUntil)
                    selectionSourceCard = null;
                return;
            }

            targets.Sort((left, right) =>
            {
                var leftId = left == null ? 0 : left.md5;
                var rightId = right == null ? 0 : right.md5;
                return leftId.CompareTo(rightId);
            });

            var source = ResolveValidSelectionSource(targets);
            var signature = BuildSelectionGuideSignature(source, targets);
            if (signature == selectionGuideSignature && selectionGuideObjects.Count > 0)
            {
                UpdateSelectionGuideBillboards();
                return;
            }

            ClearSelectionGuides();
            selectionGuideSignature = signature;
            BuildSelectionGuides(source, targets);
            UpdateSelectionGuideBillboards();
        }

        private GameCard ResolveValidSelectionSource(List<GameCard> targets)
        {
            if (selectionSourceCard != null && Time.unscaledTime <= selectionSourceValidUntil && !targets.Contains(selectionSourceCard))
            {
                if (TryGetCardWorldPoint(selectionSourceCard, out _))
                    return selectionSourceCard;
            }

            return null;
        }

        private static string BuildSelectionGuideSignature(GameCard source, List<GameCard> targets)
        {
            var signature = source == null ? "source:none" : "source:" + source.md5;
            signature += "|targets:";
            if (targets != null)
                foreach (var target in targets)
                    signature += target == null ? "0," : target.md5 + ",";
            return signature;
        }

        private void BuildSelectionGuides(GameCard source, List<GameCard> targets)
        {
            if (targets == null || targets.Count == 0)
                return;

            var sourcePoint = Vector3.zero;
            var hasSource = source != null && TryGetSelectionGuideSourcePoint(source, out sourcePoint);
            for (var targetIndex = 0; targetIndex < targets.Count; targetIndex += 1)
            {
                var target = targets[targetIndex];
                if (!TryResolveSelectionTargetPose(target, out var center, out var radius))
                    continue;

                CreateSelectionTargetRing(target, center, radius, targetIndex);
                CreateSelectionTargetBadge(target, center, radius, targetIndex, targets.Count);

                if (hasSource)
                    CreateSelectionGuideArc(source, target, sourcePoint, center + Vector3.up * 0.62f, targetIndex, targets.Count);
            }
        }

        private bool TryResolveSelectionTargetPose(GameCard target, out Vector3 center, out float radius)
        {
            center = default;
            radius = 0f;
            if (target == null)
                return false;

            if (TryGetCardActionAnchor(target, out var actionAnchor, out var actionRadius))
            {
                center = actionAnchor + Vector3.up * 0.08f;
                radius = actionRadius + 0.30f;
                return true;
            }

            if (!TryGetCardWorldBounds(target, out var bounds))
                return false;

            center = bounds.center;
            center.y = bounds.max.y + 0.08f;
            radius = Mathf.Max(bounds.extents.x, bounds.extents.z, 0.4f) + 0.34f;
            return true;
        }

        private bool TryGetSelectionGuideSourcePoint(GameCard source, out Vector3 point)
        {
            if (TryGetCardActionAnchor(source, out var anchor, out _))
            {
                point = anchor + Vector3.up * 0.34f;
                return true;
            }

            if (TryGetCardWorldPoint(source, out point))
            {
                point += Vector3.up * 0.92f;
                return true;
            }

            return false;
        }

        private void CreateSelectionTargetRing(GameCard target, Vector3 center, float radius, int targetIndex)
        {
            var ringObject = new GameObject("QuestSelectionTargetRing");
            SetQuestOverlayLayer(ringObject);
            ringObject.transform.SetParent(presentationRoot, false);
            var line = ringObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = SelectionGuideCircleSegments;
            line.numCapVertices = 4;
            line.alignment = LineAlignment.View;
            line.startWidth = SelectionGuideRingBaseWidth;
            line.endWidth = SelectionGuideRingBaseWidth;
            var color = new Color(0.24f, 1f, 0.82f, 0.90f);
            var material = CreateMaterial("QuestSelectionTargetRingMaterial", color, true);
            material.renderQueue = (int)RenderQueue.Transparent + 58;
            line.material = material;

            selectionGuideObjects.Add(ringObject);
            selectionGuideMaterials.Add(material);
            selectionGuideRings.Add(new SelectionGuideRing(target, line, targetIndex));
            UpdateSelectionTargetRing(line, center, radius, targetIndex);
        }

        private void CreateSelectionGuideArc(GameCard source, GameCard target, Vector3 from, Vector3 to, int targetIndex, int targetCount)
        {
            if ((to - from).sqrMagnitude < 0.01f)
                return;

            var lineObject = new GameObject("QuestSelectionGuideArc");
            SetQuestOverlayLayer(lineObject);
            lineObject.transform.SetParent(presentationRoot, false);
            var line = lineObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 14;
            line.numCapVertices = 5;
            line.alignment = LineAlignment.View;
            line.startWidth = Mathf.Clamp(0.12f + targetCount * 0.012f, 0.12f, 0.22f);
            line.endWidth = 0.045f;
            var color = new Color(0.22f, 0.82f, 1f, 0.64f);
            var material = CreateMaterial("QuestSelectionGuideArcMaterial", color, true);
            material.renderQueue = (int)RenderQueue.Transparent + 54;
            line.material = material;

            selectionGuideObjects.Add(lineObject);
            selectionGuideMaterials.Add(material);
            selectionGuideArcs.Add(new SelectionGuideArc(source, target, line, targetIndex));
            UpdateSelectionGuideArc(line, from, to, targetIndex, targetCount);
        }

        private void CreateSelectionTargetBadge(GameCard target, Vector3 center, float radius, int targetIndex, int targetCount)
        {
            if (presentationRoot == null)
                return;

            var badgeObject = new GameObject("QuestSelectionTargetBadge_" + targetIndex);
            SetQuestOverlayLayer(badgeObject);
            badgeObject.transform.SetParent(presentationRoot, false);
            badgeObject.transform.localPosition = presentationRoot.InverseTransformPoint(center + Vector3.up * (SelectionGuideBadgeYOffset + Mathf.Clamp(radius * 0.18f, 0f, 0.8f)));
            badgeObject.transform.localScale = Vector3.one * SelectionGuideBadgeScale;

            var backplate = new GameObject("QuestSelectionTargetBadgeBackplate", typeof(MeshFilter), typeof(MeshRenderer));
            backplate.name = "QuestSelectionTargetBadgeBackplate";
            SetQuestOverlayLayer(backplate);
            backplate.transform.SetParent(badgeObject.transform, false);
            backplate.transform.localPosition = new Vector3(0f, 0f, 0.012f);
            backplate.transform.localRotation = Quaternion.identity;
            backplate.transform.localScale = new Vector3(SelectionGuideBadgeWidth, SelectionGuideBadgeHeight, 1f);
            backplate.GetComponent<MeshFilter>().sharedMesh = GetSharedQuadMesh();
            var backplateMaterial = CreateMaterial("QuestSelectionTargetBadgeMaterial", new Color(0.02f, 0.14f, 0.18f, 0.72f), true);
            backplateMaterial.renderQueue = (int)RenderQueue.Transparent + 64;
            QuestCardProxy.ConfigureRenderer(backplate.GetComponent<MeshRenderer>(), backplateMaterial);

            var textObject = new GameObject("QuestSelectionTargetBadgeText");
            SetQuestOverlayLayer(textObject);
            textObject.transform.SetParent(badgeObject.transform, false);
            textObject.transform.localPosition = new Vector3(0f, 0.03f, 0.030f);
            textObject.transform.localRotation = Quaternion.identity;
            textObject.transform.localScale = Vector3.one;
            var text = textObject.AddComponent<TextMeshPro>();
            text.text = targetCount > 1
                ? "\u76ee\u6807 " + (targetIndex + 1) + "/" + targetCount + "  \u70b9\u9009\u6b64\u5361"
                : "\u70b9\u9009\u6b64\u5361";
            text.alignment = TextAlignmentOptions.Center;
            text.fontSize = 4.2f;
            text.fontStyle = FontStyles.Bold;
            text.enableWordWrapping = false;
            text.color = new Color(0.80f, 1f, 0.94f, 1f);
            text.outlineWidth = 0.18f;
            text.outlineColor = new Color(0f, 0f, 0f, 0.92f);
            var textRenderer = text.GetComponent<Renderer>();
            if (textRenderer != null)
            {
                textRenderer.sortingOrder = 132;
                textRenderer.shadowCastingMode = ShadowCastingMode.Off;
                textRenderer.receiveShadows = false;
            }
            TrackOwnedTextMaterial(text, selectionGuideMaterials, (int)RenderQueue.Transparent + TextOverlayRenderQueueOffset);

            var pointer = CreateSelectionTargetPointer(center, badgeObject.transform.position, targetIndex);
            selectionGuideObjects.Add(badgeObject);
            selectionGuideMaterials.Add(backplateMaterial);
            selectionGuideBadges.Add(new SelectionGuideBadge(target, badgeObject.transform, pointer));
        }

        private LineRenderer CreateSelectionTargetPointer(Vector3 from, Vector3 to, int targetIndex)
        {
            if (presentationRoot == null || (to - from).sqrMagnitude < 0.01f)
                return null;

            var pointerObject = new GameObject("QuestSelectionTargetPointer_" + targetIndex);
            SetQuestOverlayLayer(pointerObject);
            pointerObject.transform.SetParent(presentationRoot, false);
            var line = pointerObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 2;
            line.numCapVertices = 5;
            line.alignment = LineAlignment.View;
            line.startWidth = 0.08f;
            line.endWidth = 0.18f;
            var color = new Color(0.34f, 1f, 0.86f, 0.62f);
            var material = CreateMaterial("QuestSelectionTargetPointerMaterial", color, true);
            material.renderQueue = (int)RenderQueue.Transparent + 62;
            line.material = material;
            line.SetPosition(0, presentationRoot.InverseTransformPoint(to));
            line.SetPosition(1, presentationRoot.InverseTransformPoint(from + Vector3.up * 0.24f));
            selectionGuideObjects.Add(pointerObject);
            selectionGuideMaterials.Add(material);
            return line;
        }

        private void UpdateSelectionGuideBillboards()
        {
            UpdateSelectionGuideArcs();
            UpdateSelectionGuideRings();

            for (var index = selectionGuideBadges.Count - 1; index >= 0; index -= 1)
            {
                var badge = selectionGuideBadges[index];
                if (badge == null || badge.Root == null || !TryResolveSelectionTargetPose(badge.Target, out var center, out var radius))
                {
                    DestroySelectionGuideObject(badge?.Root == null ? null : badge.Root.gameObject);
                    DestroySelectionGuideObject(badge?.Pointer == null ? null : badge.Pointer.gameObject);
                    selectionGuideBadges.RemoveAt(index);
                    continue;
                }

                var badgeWorldPosition = center + Vector3.up * (SelectionGuideBadgeYOffset + Mathf.Clamp(radius * 0.18f, 0f, 0.8f));
                badge.Root.localPosition = presentationRoot == null
                    ? badgeWorldPosition
                    : presentationRoot.InverseTransformPoint(badgeWorldPosition);
                if (badge.Pointer != null && presentationRoot != null)
                {
                    badge.Pointer.SetPosition(0, presentationRoot.InverseTransformPoint(badge.Root.position));
                    badge.Pointer.SetPosition(1, presentationRoot.InverseTransformPoint(center + Vector3.up * 0.24f));
                }

                FaceTextToCamera(badge.Root);
                var pulse = (Mathf.Sin(Time.unscaledTime * 3.1f + index * 0.73f) + 1f) * 0.5f;
                badge.Root.localScale = Vector3.one * SelectionGuideBadgeScale * (1f + pulse * 0.075f);
            }
        }

        private void UpdateSelectionGuideArcs()
        {
            for (var index = selectionGuideArcs.Count - 1; index >= 0; index -= 1)
            {
                var arc = selectionGuideArcs[index];
                if (arc == null || arc.Line == null)
                {
                    selectionGuideArcs.RemoveAt(index);
                    continue;
                }

                var sourcePoint = Vector3.zero;
                var targetCenter = Vector3.zero;
                var hasSource = arc.Source != null && TryGetSelectionGuideSourcePoint(arc.Source, out sourcePoint);
                var hasTarget = arc.Target != null && TryResolveSelectionTargetPose(arc.Target, out targetCenter, out _);
                if (!hasSource || !hasTarget)
                {
                    DestroySelectionGuideObject(arc.Line.gameObject);
                    selectionGuideArcs.RemoveAt(index);
                    continue;
                }

                UpdateSelectionGuideArc(arc.Line, sourcePoint, targetCenter + Vector3.up * 0.62f, arc.TargetIndex, selectionGuideArcs.Count);
            }
        }

        private void UpdateSelectionGuideRings()
        {
            for (var index = selectionGuideRings.Count - 1; index >= 0; index -= 1)
            {
                var ring = selectionGuideRings[index];
                if (ring == null || ring.Line == null || !TryResolveSelectionTargetPose(ring.Target, out var center, out var radius))
                {
                    DestroySelectionGuideObject(ring?.Line == null ? null : ring.Line.gameObject);
                    selectionGuideRings.RemoveAt(index);
                    continue;
                }

                UpdateSelectionTargetRing(ring.Line, center, radius, ring.TargetIndex);
            }
        }

        private void UpdateSelectionTargetRing(LineRenderer line, Vector3 center, float radius, int targetIndex)
        {
            if (line == null || presentationRoot == null)
                return;

            var pulse = (Mathf.Sin(Time.unscaledTime * 4.1f + targetIndex * 0.62f) + 1f) * 0.5f;
            var localCenter = presentationRoot.InverseTransformPoint(center);
            var localRadius = (radius + pulse * SelectionGuideRingPulseRadius) / GetPresentationRootWorldScale();
            for (var index = 0; index < SelectionGuideCircleSegments; index += 1)
            {
                var angle = Mathf.PI * 2f * index / SelectionGuideCircleSegments;
                var position = localCenter + new Vector3(Mathf.Cos(angle) * localRadius, 0f, Mathf.Sin(angle) * localRadius);
                line.SetPosition(index, position);
            }

            var width = SelectionGuideRingBaseWidth + pulse * SelectionGuideRingPulseWidth;
            line.startWidth = width;
            line.endWidth = width;
            var color = new Color(0.24f, 1f, 0.82f, 0.66f + pulse * 0.28f);
            line.startColor = color;
            line.endColor = color;
        }

        private void UpdateSelectionGuideArc(LineRenderer line, Vector3 from, Vector3 to, int targetIndex, int targetCount)
        {
            if (line == null || presentationRoot == null)
                return;

            var localFrom = presentationRoot.InverseTransformPoint(from);
            var localTo = presentationRoot.InverseTransformPoint(to);
            var planarDistance = Vector3.Distance(new Vector3(localFrom.x, 0f, localFrom.z), new Vector3(localTo.x, 0f, localTo.z));
            var apex = Mathf.Clamp(planarDistance * 0.16f, 0.65f, 2.6f);
            var pulse = (Mathf.Sin(Time.unscaledTime * 3.7f + targetIndex * 0.47f) + 1f) * 0.5f;
            for (var index = 0; index < line.positionCount; index += 1)
            {
                var t = index / (float)(line.positionCount - 1);
                var position = Vector3.Lerp(localFrom, localTo, t);
                position.y += Mathf.Sin(t * Mathf.PI) * (apex + pulse * 0.16f);
                line.SetPosition(index, position);
            }

            var color = new Color(0.22f, 0.82f, 1f, 0.46f + pulse * 0.20f);
            line.startColor = color;
            line.endColor = new Color(color.r, color.g, color.b, color.a * 0.62f);
            line.startWidth = Mathf.Clamp(0.12f + Mathf.Max(1, targetCount) * 0.012f + pulse * 0.025f, 0.12f, 0.24f);
            line.endWidth = 0.045f + pulse * 0.018f;
        }

        private float GetPresentationRootWorldScale()
        {
            if (presentationRoot == null)
                return 1f;

            var scale = presentationRoot.lossyScale;
            return Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z), 0.001f);
        }

        private void ClearSelectionGuides()
        {
            foreach (var material in selectionGuideMaterials)
                if (material != null)
                    Destroy(material);
            selectionGuideMaterials.Clear();

            foreach (var guide in selectionGuideObjects)
                if (guide != null)
                    Destroy(guide);
            selectionGuideObjects.Clear();
            selectionGuideRings.Clear();
            selectionGuideBadges.Clear();
            selectionGuideArcs.Clear();
            selectionGuideSignature = null;
        }

        private void DestroySelectionGuideObject(GameObject guide)
        {
            if (guide == null)
                return;

            selectionGuideObjects.Remove(guide);
            var renderers = guide.GetComponentsInChildren<Renderer>(true);
            foreach (var renderer in renderers)
            {
                if (renderer == null)
                    continue;

                var materials = renderer.sharedMaterials;
                foreach (var material in materials)
                {
                    if (material == null || !selectionGuideMaterials.Remove(material))
                        continue;
                    Destroy(material);
                }
            }

            Destroy(guide);
        }

        private void UpdateChainGuides(OcgCore core)
        {
            if (core?.cardsInChain == null || core.cardsInChain.Count == 0 || presentationRoot == null || worldAnchor == null)
            {
                ClearChainGuides();
                return;
            }

            var count = core.cardsInChain.Count;
            var signature = BuildChainGuideSignature(core, count);
            if (signature == chainGuideSignature && chainGuideObjects.Count > 0)
            {
                UpdateChainGuideBillboards();
                return;
            }

            ClearChainGuides();
            chainGuideSignature = signature;
            BuildChainGuides(core, count);
            UpdateChainGuideBillboards();
        }

        private static string BuildChainGuideSignature(OcgCore core, int count)
        {
            if (core == null || count <= 0)
                return string.Empty;

            var signature = "count:" + count;
            var visibleCount = Mathf.Min(ChainGuideMaxCards, count);
            var start = Mathf.Max(0, count - visibleCount);
            for (var index = start; index < count; index += 1)
            {
                var card = GetChainCard(core, index);
                var code = GetChainCode(core, index, card);
                var controller = GetChainController(core, index, card);
                var gps = card == null ? null : card.p;
                signature += "|"
                    + index
                    + ":"
                    + code
                    + ":"
                    + controller
                    + ":"
                    + (card == null ? 0 : card.md5)
                    + ":"
                    + (gps == null ? 0 : gps.location)
                    + ":"
                    + (gps == null ? 0 : gps.sequence)
                    + ":"
                    + (gps == null ? 0 : gps.position);
            }

            return signature;
        }

        private void BuildChainGuides(OcgCore core, int count)
        {
            var visibleCount = Mathf.Min(ChainGuideMaxCards, count);
            var start = Mathf.Max(0, count - visibleCount);
            for (var visibleIndex = 0; visibleIndex < visibleCount; visibleIndex += 1)
            {
                var chainIndex = start + visibleIndex;
                var card = GetChainCard(core, chainIndex);
                if (card == null || !TryGetChainSourcePoint(card, out var source, out var sourceRadius))
                    continue;

                var controller = GetChainController(core, chainIndex, card);
                var target = ResolveChainGuideTargetWorldPoint(visibleIndex, visibleCount);
                CreateChainGuideArc(card, controller, chainIndex, visibleIndex, visibleCount, source, target);
                CreateChainGuideBadge(card, controller, chainIndex + 1, visibleIndex, source, sourceRadius);
            }
        }

        private bool TryGetChainSourcePoint(GameCard card, out Vector3 point, out float radius)
        {
            point = default;
            radius = 0f;
            if (card == null)
                return false;

            if (TryGetCardActionAnchor(card, out var anchor, out var actionRadius))
            {
                point = anchor + Vector3.up * 0.34f;
                radius = Mathf.Max(actionRadius, 1.2f);
                return true;
            }

            if (TryGetCardWorldPoint(card, out var position))
            {
                point = position + Vector3.up * 1.05f;
                radius = 2.2f;
                return true;
            }

            return false;
        }

        private Vector3 ResolveChainGuideTargetWorldPoint(int visibleIndex, int visibleCount)
        {
            var offsetX = (visibleIndex - (visibleCount - 1) * 0.5f) * ChainGuideTargetSpacing;
            var local = ChainGuidePanelLocalCenter + new Vector3(offsetX, -1.45f, 0f);
            return worldAnchor == null ? local : worldAnchor.TransformPoint(local);
        }

        private void CreateChainGuideArc(
            GameCard card,
            uint controller,
            int chainIndex,
            int visibleIndex,
            int visibleCount,
            Vector3 from,
            Vector3 to)
        {
            if (presentationRoot == null || (to - from).sqrMagnitude < 0.01f)
                return;

            var lineObject = new GameObject("QuestChainGuideArc_" + (chainIndex + 1));
            SetQuestOverlayLayer(lineObject);
            lineObject.transform.SetParent(presentationRoot, false);
            var line = lineObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = ChainGuideArcSegments;
            line.numCapVertices = 5;
            line.alignment = LineAlignment.View;
            line.startWidth = 0.13f;
            line.endWidth = 0.05f;
            var color = ResolveChainGuideColor(controller, chainIndex);
            var material = CreateMaterial("QuestChainGuideArcMaterial", color, true);
            material.renderQueue = (int)RenderQueue.Transparent + 66;
            line.material = material;

            chainGuideObjects.Add(lineObject);
            chainGuideMaterials.Add(material);
            chainGuideArcs.Add(new ChainGuideArc(card, line, controller, chainIndex, visibleIndex, visibleCount));
            UpdateChainGuideArc(line, from, to, controller, chainIndex, visibleIndex, visibleCount);
        }

        private void CreateChainGuideBadge(
            GameCard card,
            uint controller,
            int chainNumber,
            int visibleIndex,
            Vector3 source,
            float sourceRadius)
        {
            if (presentationRoot == null)
                return;

            var badgeObject = new GameObject("QuestChainGuideBadge_" + chainNumber);
            SetQuestOverlayLayer(badgeObject);
            badgeObject.transform.SetParent(presentationRoot, false);
            badgeObject.transform.localPosition = presentationRoot.InverseTransformPoint(source + Vector3.up * (ChainGuideBadgeYOffset + Mathf.Clamp(sourceRadius * 0.06f, 0f, 0.55f)));
            badgeObject.transform.localScale = Vector3.one * ChainGuideBadgeScale;

            var backplate = new GameObject("QuestChainGuideBadgeBackplate", typeof(MeshFilter), typeof(MeshRenderer));
            SetQuestOverlayLayer(backplate);
            backplate.transform.SetParent(badgeObject.transform, false);
            backplate.transform.localPosition = new Vector3(0f, 0f, 0.012f);
            backplate.transform.localRotation = Quaternion.identity;
            backplate.transform.localScale = new Vector3(ChainGuideBadgeWidth, ChainGuideBadgeHeight, 1f);
            backplate.GetComponent<MeshFilter>().sharedMesh = GetSharedQuadMesh();
            var color = ResolveChainGuideColor(controller, chainNumber - 1);
            var backplateMaterial = CreateMaterial("QuestChainGuideBadgeMaterial", new Color(color.r * 0.18f, color.g * 0.18f, color.b * 0.18f, 0.74f), true);
            backplateMaterial.renderQueue = (int)RenderQueue.Transparent + 70;
            QuestCardProxy.ConfigureRenderer(backplate.GetComponent<MeshRenderer>(), backplateMaterial);

            var textObject = new GameObject("QuestChainGuideBadgeText");
            SetQuestOverlayLayer(textObject);
            textObject.transform.SetParent(badgeObject.transform, false);
            textObject.transform.localPosition = new Vector3(0f, 0.03f, 0.030f);
            textObject.transform.localRotation = Quaternion.identity;
            textObject.transform.localScale = Vector3.one;
            var text = textObject.AddComponent<TextMeshPro>();
            text.text = "C" + chainNumber;
            text.alignment = TextAlignmentOptions.Center;
            text.fontSize = 4.45f;
            text.fontStyle = FontStyles.Bold;
            text.enableWordWrapping = false;
            text.color = new Color(color.r, color.g, color.b, 1f);
            text.outlineWidth = 0.20f;
            text.outlineColor = new Color(0f, 0f, 0f, 0.94f);
            var textRenderer = text.GetComponent<Renderer>();
            if (textRenderer != null)
            {
                textRenderer.sortingOrder = 134;
                textRenderer.shadowCastingMode = ShadowCastingMode.Off;
                textRenderer.receiveShadows = false;
            }
            TrackOwnedTextMaterial(text, chainGuideMaterials, (int)RenderQueue.Transparent + TextOverlayRenderQueueOffset);

            chainGuideObjects.Add(badgeObject);
            chainGuideMaterials.Add(backplateMaterial);
            chainGuideBadges.Add(new ChainGuideBadge(card, badgeObject.transform, visibleIndex, sourceRadius));
        }

        private void UpdateChainGuideBillboards()
        {
            UpdateChainGuideArcs();

            for (var index = chainGuideBadges.Count - 1; index >= 0; index -= 1)
            {
                var badge = chainGuideBadges[index];
                if (badge == null || badge.Root == null || !TryGetChainSourcePoint(badge.Card, out var source, out var sourceRadius))
                {
                    DestroyChainGuideObject(badge?.Root == null ? null : badge.Root.gameObject);
                    chainGuideBadges.RemoveAt(index);
                    continue;
                }

                var badgeWorldPosition = source + Vector3.up * (ChainGuideBadgeYOffset + Mathf.Clamp(sourceRadius * 0.06f, 0f, 0.55f));
                badge.Root.localPosition = presentationRoot == null
                    ? badgeWorldPosition
                    : presentationRoot.InverseTransformPoint(badgeWorldPosition);
                FaceTextToCamera(badge.Root);
                var pulse = (Mathf.Sin(Time.unscaledTime * 3.9f + badge.VisibleIndex * 0.58f) + 1f) * 0.5f;
                badge.Root.localScale = Vector3.one * ChainGuideBadgeScale * (1f + pulse * 0.085f);
            }
        }

        private void UpdateChainGuideArcs()
        {
            for (var index = chainGuideArcs.Count - 1; index >= 0; index -= 1)
            {
                var arc = chainGuideArcs[index];
                if (arc == null || arc.Line == null)
                {
                    chainGuideArcs.RemoveAt(index);
                    continue;
                }

                if (!TryGetChainSourcePoint(arc.Card, out var source, out _))
                {
                    DestroyChainGuideObject(arc.Line.gameObject);
                    chainGuideArcs.RemoveAt(index);
                    continue;
                }

                var target = ResolveChainGuideTargetWorldPoint(arc.VisibleIndex, arc.VisibleCount);
                UpdateChainGuideArc(arc.Line, source, target, arc.Controller, arc.ChainIndex, arc.VisibleIndex, arc.VisibleCount);
            }
        }

        private void UpdateChainGuideArc(
            LineRenderer line,
            Vector3 from,
            Vector3 to,
            uint controller,
            int chainIndex,
            int visibleIndex,
            int visibleCount)
        {
            if (line == null || presentationRoot == null)
                return;

            var localFrom = presentationRoot.InverseTransformPoint(from);
            var localTo = presentationRoot.InverseTransformPoint(to);
            var planarDistance = Vector3.Distance(new Vector3(localFrom.x, 0f, localFrom.z), new Vector3(localTo.x, 0f, localTo.z));
            var apex = Mathf.Clamp(planarDistance * 0.18f, 1.35f, 6.2f);
            var pulse = (Mathf.Sin(Time.unscaledTime * 4.5f + visibleIndex * 0.67f) + 1f) * 0.5f;
            for (var index = 0; index < line.positionCount; index += 1)
            {
                var t = index / (float)(line.positionCount - 1);
                var position = Vector3.Lerp(localFrom, localTo, t);
                position.y += Mathf.Sin(t * Mathf.PI) * (apex + pulse * 0.28f);
                position.x += Mathf.Sin(t * Mathf.PI) * (visibleIndex - (visibleCount - 1) * 0.5f) * 0.12f;
                line.SetPosition(index, position);
            }

            var color = ResolveChainGuideColor(controller, chainIndex);
            color.a = 0.42f + pulse * 0.24f;
            line.startColor = color;
            line.endColor = new Color(color.r, color.g, color.b, color.a * 0.62f);
            line.startWidth = 0.13f + pulse * 0.035f + Mathf.Clamp(visibleCount * 0.006f, 0f, 0.04f);
            line.endWidth = 0.050f + pulse * 0.015f;
        }

        private static Color ResolveChainGuideColor(uint controller, int chainIndex)
        {
            if (controller == 0)
                return chainIndex % 2 == 0
                    ? new Color(0.32f, 1f, 0.96f, 0.70f)
                    : new Color(0.55f, 0.82f, 1f, 0.70f);

            return chainIndex % 2 == 0
                ? new Color(1f, 0.73f, 0.26f, 0.70f)
                : new Color(1f, 0.48f, 0.36f, 0.70f);
        }

        private void ClearChainGuides()
        {
            foreach (var material in chainGuideMaterials)
                if (material != null)
                    Destroy(material);
            chainGuideMaterials.Clear();

            foreach (var guide in chainGuideObjects)
                if (guide != null)
                    Destroy(guide);
            chainGuideObjects.Clear();
            chainGuideArcs.Clear();
            chainGuideBadges.Clear();
            chainGuideSignature = null;
        }

        private void DestroyChainGuideObject(GameObject guide)
        {
            if (guide == null)
                return;

            chainGuideObjects.Remove(guide);
            var renderers = guide.GetComponentsInChildren<Renderer>(true);
            foreach (var renderer in renderers)
            {
                if (renderer == null)
                    continue;

                var materials = renderer.sharedMaterials;
                foreach (var material in materials)
                {
                    if (material == null || !chainGuideMaterials.Remove(material))
                        continue;
                    Destroy(material);
                }
            }

            Destroy(guide);
        }

        private static GameCard GetChainCard(OcgCore core, int index)
        {
            if (core?.cardsInChain == null || index < 0 || index >= core.cardsInChain.Count)
                return null;
            return core.cardsInChain[index];
        }

        private static int GetChainCode(OcgCore core, int index, GameCard card)
        {
            if (core?.codesInChain != null && index >= 0 && index < core.codesInChain.Count && core.codesInChain[index] > 0)
                return core.codesInChain[index];
            var data = card == null ? null : card.GetData();
            return data == null ? 0 : data.Id;
        }

        private static uint GetChainController(OcgCore core, int index, GameCard card)
        {
            if (core?.controllerInChain != null && index >= 0 && index < core.controllerInChain.Count)
                return core.controllerInChain[index];
            if (card?.p != null)
                return card.p.controller;
            return 0;
        }

        private void EnsureRoot()
        {
            if (worldAnchor == null)
                return;

            if (proxyRoot == null)
            {
                var rootObject = new GameObject("QuestDuelReplicaVisibleLayer");
                SetQuestOverlayLayer(rootObject);
                proxyRoot = rootObject.transform;
            }

            if (proxyRoot.parent != worldAnchor)
                proxyRoot.SetParent(worldAnchor, false);

            proxyRoot.localPosition = Vector3.zero;
            proxyRoot.localRotation = Quaternion.identity;
            proxyRoot.localScale = Vector3.one;
            if (!proxyRoot.gameObject.activeSelf)
                proxyRoot.gameObject.SetActive(true);

            if (pileRoot == null)
            {
                var pileObject = new GameObject("QuestDuelReplicaPiles");
                SetQuestOverlayLayer(pileObject);
                pileRoot = pileObject.transform;
                pileRoot.SetParent(proxyRoot, false);
            }

            if (presentationRoot == null)
            {
                var presentationObject = new GameObject("QuestDuelReplicaPresentation");
                SetQuestOverlayLayer(presentationObject);
                presentationRoot = presentationObject.transform;
                presentationRoot.SetParent(proxyRoot, false);
            }
        }

        private void HideAllProxies()
        {
            foreach (var proxy in cardProxies.Values)
            {
                if (proxy.Root != null && proxy.Root.activeSelf)
                    proxy.Root.SetActive(false);
            }

            foreach (var pile in pileProxies.Values)
            {
                if (pile.Root != null && pile.Root.activeSelf)
                    pile.Root.SetActive(false);
            }
        }

        private void HandleDuelPresentationEvent(DuelPresentationEvent evt)
        {
            if (evt == null || worldAnchor == null)
            {
                DuelPresentationDirector.Defer(evt);
                return;
            }

            EnsureRoot();
            if (presentationRoot == null || proxyRoot == null || !proxyRoot.gameObject.activeInHierarchy)
            {
                DuelPresentationDirector.Defer(evt);
                return;
            }

            LogPresentationEvent(evt);

            switch (evt.Kind)
            {
                case DuelPresentationKind.CardMoved:
                    PlayCardMovePresentation(evt);
                    break;
                case DuelPresentationKind.CardSet:
                    PlayCardPulse(evt.Card, new Color(0.30f, 0.42f, 0.95f, 0.70f), evt.Weight, 1.18f);
                    break;
                case DuelPresentationKind.CardSummoned:
                    if (ShouldSuppressDuplicateSummon(evt))
                        break;
                    var summonProfile = QuestSummonPresentationProfileCatalog.Resolve(evt.SummonKind);
                    var summonColor = summonProfile.ResolvePrimaryColor(ResolveSummonColor(evt));
                    var summonPulseSize = summonProfile.PulseSize > 0f
                        ? summonProfile.PulseSize
                        : ResolveSummonPulseSize(evt.SummonKind);
                    PlayStagedSummonPresentation(evt, summonColor, summonPulseSize, summonProfile);
                    LogSummonPresentationProfile(evt, summonProfile);
                    PlayQuestMateAction(evt.Controller, Mate.MateAction.Random);
                    break;
                case DuelPresentationKind.CardActivated:
                    PlayCardPulse(evt.Card, new Color(0.45f, 0.92f, 1f, 0.82f), evt.Weight, 1.32f);
                    PlayFloatingText(ResolveCardWorldPoint(evt.Card), evt.ChainIndex > 1 ? "CHAIN " + evt.ChainIndex : "\u53d1\u52a8", new Color(0.45f, 0.92f, 1f, 1f), evt.Weight);
                    SendPresentationHaptic(evt.Weight, evt.Controller);
                    break;
                case DuelPresentationKind.ChainStacked:
                    PlayCardPulse(evt.Card, new Color(1f, 0.78f, 0.24f, 0.82f), evt.Weight, 1.42f);
                    PlayFloatingText(ResolveCardWorldPoint(evt.Card), "CHAIN " + evt.ChainIndex, new Color(1f, 0.82f, 0.28f, 1f), evt.Weight);
                    SendPresentationHaptic(evt.Weight, evt.Controller);
                    break;
                case DuelPresentationKind.CardDestroyed:
                    PlayCardPulse(evt.Card, new Color(1f, 0.18f, 0.12f, 0.86f), evt.Weight, 1.55f);
                    SendPresentationHaptic(evt.Weight, evt.Controller);
                    break;
                case DuelPresentationKind.CardSentToGrave:
                    PlayMoveLine(evt, new Color(0.62f, 0.68f, 0.78f, 0.92f));
                    PlayPulseAt(ResolveGpsWorldPoint(evt.To, evt.Card), new Color(0.45f, 0.52f, 0.70f, 0.55f), evt.Weight, 1.12f);
                    break;
                case DuelPresentationKind.CardBanished:
                    PlayMoveLine(evt, new Color(0.36f, 0.82f, 1f, 0.96f));
                    PlayPulseAt(ResolveGpsWorldPoint(evt.To, evt.Card), new Color(0.20f, 0.68f, 1f, 0.66f), evt.Weight, 1.26f);
                    SendPresentationHaptic(evt.Weight, evt.Controller);
                    break;
                case DuelPresentationKind.AttackDeclared:
                    PlayQuestMateAction(evt.Controller, Mate.MateAction.Attack);
                    PlayAttackCharge(evt);
                    PlayAttackTargetWarning(evt);
                    SchedulePresentation(evt.Final ? 0.24f : 0.20f, () =>
                    {
                        PlayAttackLine(evt);
                        PlayAttackProjectile(evt);
                        PlayAttackPortraitLunge(evt);
                    });
                    PlayFloatingText(
                        ResolveCardWorldPoint(evt.Card),
                        evt.Final ? "FINAL" : evt.Direct ? "DIRECT" : "\u653b\u51fb",
                        new Color(1f, 0.38f, 0.18f, 1f),
                        evt.Weight);
                    SendPresentationHaptic(evt.Weight, evt.Controller);
                    break;
                case DuelPresentationKind.AttackImpact:
                    PlayAttackImpact(evt);
                    PlayAttackTargetReaction(evt);
                    SendPresentationHaptic(evt.Weight, evt.Controller);
                    break;
                case DuelPresentationKind.Damage:
                    PlayDamageText(evt.Controller, -Mathf.Abs(evt.Value), evt.Final ? DuelPresentationWeight.Finisher : evt.Weight);
                    SendPresentationHaptic(evt.Final ? DuelPresentationWeight.Finisher : evt.Weight, evt.Controller);
                    break;
                case DuelPresentationKind.Recover:
                    PlayDamageText(evt.Controller, Mathf.Abs(evt.Value), evt.Weight);
                    break;
                case DuelPresentationKind.PhaseChanged:
                    PlayPhaseText(evt.Controller, evt.Phase);
                    if (evt.Phase == DuelPhase.Battle)
                        PlayQuestMateAction(evt.Controller, Mate.MateAction.BattlePhase);
                    break;
            }
        }

        private void PlayQuestMateAction(int controller, Mate.MateAction action)
        {
            var mate = controller == 0 ? questNearMate : questFarMate;
            if (mate != null && mate.gameObject.activeInHierarchy)
                mate.Play(action);
        }

        private void SuppressNonDuelMateInstances(OcgCore core)
        {
            if (core == null)
                return;

            foreach (var mate in FindObjectsByType<Mate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mate == null || mate.GetComponentInParent<QuestMate3DProxy>() != null)
                    continue;
                mate.enabled = false;
                if (mate.gameObject.activeSelf)
                    mate.gameObject.SetActive(false);
                foreach (var renderer in mate.GetComponentsInChildren<Renderer>(true))
                    renderer.forceRenderingOff = true;
                foreach (var collider in mate.GetComponentsInChildren<Collider>(true))
                    collider.enabled = false;
                foreach (var director in mate.GetComponentsInChildren<PlayableDirector>(true))
                    director.enabled = false;
                foreach (var animator in mate.GetComponentsInChildren<Animator>(true))
                    animator.enabled = false;
                foreach (var particle in mate.GetComponentsInChildren<ParticleSystem>(true))
                    particle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        private void SyncQuestMates(OcgCore core)
        {
            if (core == null || proxyRoot == null)
                return;

            nearMateAnchor = EnsureMateAnchor(
                nearMateAnchor,
                nameof(QuestMateNearAnchor),
                QuestMateNearLocalPosition,
                ResolveQuestMateLocalRotation(QuestMateNearLocalPosition));
            farMateAnchor = EnsureMateAnchor(
                farMateAnchor,
                nameof(QuestMateFarAnchor),
                QuestMateFarLocalPosition,
                ResolveQuestMateLocalRotation(QuestMateFarLocalPosition));

            EnsureQuestDuelMate(core, 0, nearMateAnchor, QuestMateNearHeight);
            EnsureQuestDuelMate(core, 1, farMateAnchor, QuestMateFarHeight);
        }

        private static Quaternion ResolveQuestMateLocalRotation(Vector3 localPosition)
        {
            var forward = QuestMateLookTarget - localPosition;
            forward.y = 0f;
            return forward.sqrMagnitude < 0.001f ? Quaternion.identity : Quaternion.LookRotation(forward.normalized, Vector3.up);
        }

        private Transform EnsureMateAnchor(Transform anchor, string name, Vector3 localPosition, Quaternion localRotation)
        {
            var attachmentRoot = proxyRoot;
            if (attachmentRoot == null)
                return anchor;
            if (anchor == null)
            {
                var anchorObject = new GameObject(name);
                SetQuestOverlayLayer(anchorObject);
                anchor = anchorObject.transform;
                anchor.SetParent(attachmentRoot, false);
                anchor.localPosition = localPosition;
                anchor.localRotation = localRotation;
                anchor.localScale = Vector3.one;
            }
            else if (anchor.parent != attachmentRoot)
            {
                anchor.SetParent(attachmentRoot, false);
                anchor.localPosition = localPosition;
                anchor.localRotation = localRotation;
                anchor.localScale = Vector3.one;
            }
            return anchor;
        }

        private void EnsureQuestDuelMate(OcgCore core, int controller, Transform anchor, float targetHeight)
        {
            if (core == null || anchor == null)
                return;

            var sourceMate = core.GetQuestMate(controller);
            var code = sourceMate == null || sourceMate.code == Items.noneCode
                ? ResolveQuestDuelMateCode(core, controller)
                : sourceMate.code;
            if (code == Items.noneCode)
                return;
            var currentMate = controller == 0 ? questNearMate : questFarMate;
            var currentCode = controller == 0 ? questNearMateCode : questFarMateCode;
            var loading = controller == 0 ? questNearMateLoading : questFarMateLoading;
            if (currentMate != null && currentCode == code)
                return;
            if (loading)
                return;

            StartCoroutine(LoadQuestDuelMate(controller, code, anchor, targetHeight));
        }

        private static int ResolveQuestDuelMateCode(OcgCore core, int controller)
        {
            var fallback = Program.items != null && Program.items.mates != null && Program.items.mates.Count > 0
                ? Program.items.mates[0].id
                : Items.noneCode;
            var configured = Config.Get(core.condition + nameof(Mate) + controller, fallback.ToString());
            if (!int.TryParse(configured, out var code))
                code = fallback;
            var overrideDeckAppearanceKey = new string(new[] { (char)79, (char)118, (char)101, (char)114, (char)114, (char)105, (char)100, (char)101, (char)68, (char)101, (char)99, (char)107, (char)65, (char)112, (char)112, (char)101, (char)97, (char)114, (char)97, (char)110, (char)99, (char)101 });
            if (controller == 0 && core.deck != null && !Config.GetBool(overrideDeckAppearanceKey, false))
                code = core.deck.Mate;
            return code;
        }

        private IEnumerator LoadQuestDuelMate(int controller, int code, Transform anchor, float targetHeight)
        {
            if (controller == 0)
                questNearMateLoading = true;
            else
                questFarMateLoading = true;

            var loader = ABLoader.LoadMateAsync(code);
            while (loader.MoveNext())
                yield return null;
            var mate = loader.Current;
            if (mate != null && anchor != null)
            {
                DestroyQuestDuelMate(controller);
                mate.gameObject.SetActive(false);
                var actorObject = new GameObject(nameof(QuestMate3DProxy) + ((char)95) + code);
                SetQuestOverlayLayer(actorObject);
                var actor = actorObject.transform;
                actor.SetParent(anchor, false);
                actor.localPosition = Vector3.zero;
                actor.localRotation = Quaternion.identity;
                actor.localScale = Vector3.one;
                var calibrationObject = new GameObject(nameof(QuestMate3DProxy) + nameof(Transform));
                SetQuestOverlayLayer(calibrationObject);
                var calibrationRoot = calibrationObject.transform;
                calibrationRoot.SetParent(actor, false);
                calibrationRoot.localPosition = Vector3.zero;
                calibrationRoot.localRotation = Quaternion.identity;
                calibrationRoot.localScale = Vector3.one;
                mate.transform.SetParent(calibrationRoot, false);
                mate.transform.localPosition = Vector3.zero;
                mate.transform.localRotation = Quaternion.identity;
                SetQuestOverlayLayer(mate.gameObject);
                mate.parent = calibrationRoot;
                var proxy = actorObject.AddComponent<QuestMate3DProxy>();
                mate.enabled = true;
                mate.gameObject.SetActive(true);
                yield return null;
                yield return new WaitForSeconds(0.1f);
                proxy.Initialize(mate, calibrationRoot);
                mate.gameObject.SetActive(true);
                proxy.PrepareForDisplay();
                NormalizeQuestMateScale(calibrationRoot, targetHeight);
                proxy.LockPose();
                if (controller == 0)
                {
                    questNearMate = proxy;
                    questNearMateCode = code;
                }
                else
                {
                    questFarMate = proxy;
                    questFarMateCode = code;
                }
                proxy.gameObject.SetActive(true);
                proxy.PrepareForDisplay();
                proxy.Play(Mate.MateAction.Entry);
            }

            if (controller == 0)
                questNearMateLoading = false;
            else
                questFarMateLoading = false;
        }

        private static void NormalizeQuestMateScale(Transform mate, float targetHeight)
        {
            var renderers = System.Array.ConvertAll(
                mate.GetComponentsInChildren<SkinnedMeshRenderer>(true),
                renderer => (Renderer)renderer);
            if (renderers.Length == 0)
                renderers = mate.GetComponentsInChildren<Renderer>(true);
            var bounds = new Bounds();
            var hasBounds = TryGetQuestMateBounds(renderers, ref bounds);
            if (!hasBounds || bounds.size.y < 0.01f)
                return;

            mate.localScale *= Mathf.Clamp(targetHeight / bounds.size.y, 0.12f, 8f);
            if (TryGetQuestMateBounds(renderers, ref bounds))
                mate.position += Vector3.up * (mate.position.y - bounds.min.y);
        }

        private static bool TryGetQuestMateBounds(Renderer[] renderers, ref Bounds bounds)
        {
            var hasBounds = false;
            foreach (var renderer in renderers)
            {
                if (renderer == null)
                    continue;
                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                    bounds.Encapsulate(renderer.bounds);
            }
            return hasBounds;
        }

        private void DestroyQuestDuelMate(int controller)
        {
            var mate = controller == 0 ? questNearMate : questFarMate;
            if (mate != null)
            {
                Destroy(mate.gameObject);
            }
            if (controller == 0)
            {
                questNearMate = null;
                questNearMateCode = int.MinValue;
            }
            else
            {
                questFarMate = null;
                questFarMateCode = int.MinValue;
            }
        }

        private void DestroyQuestDuelMates()
        {
            DestroyQuestDuelMate(0);
            DestroyQuestDuelMate(1);
        }

        private void SchedulePresentation(float delay, Action action)
        {
            if (action == null)
                return;

            Tween tween = null;
            tween = DOVirtual.DelayedCall(delay, () =>
            {
                pendingPresentationTweens.Remove(tween);
                if (!isActiveAndEnabled || presentationRoot == null || proxyRoot == null || !proxyRoot.gameObject.activeInHierarchy)
                    return;
                action();
            });
            tween.OnKill(() => pendingPresentationTweens.Remove(tween));
            pendingPresentationTweens.Add(tween);
        }

        private void KillPendingPresentationTweens()
        {
            for (var i = pendingPresentationTweens.Count - 1; i >= 0; i -= 1)
            {
                var tween = pendingPresentationTweens[i];
                if (tween != null && tween.IsActive())
                    tween.Kill(false);
            }

            pendingPresentationTweens.Clear();
        }

        private void LogPresentationEvent(DuelPresentationEvent evt)
        {
            if (!QuestRuntimeDebugSettings.EventLog || evt == null)
                return;

            var now = Time.unscaledTime;
            if (now - lastPresentationEventLogTime < 0.10f)
            {
                suppressedPresentationEventLogCount += 1;
                return;
            }

            lastPresentationEventLogTime = now;
            var suppressed = suppressedPresentationEventLogCount;
            suppressedPresentationEventLogCount = 0;
            Debug.LogFormat(
                "Quest presentation event. Kind={0}, Move={1}, Summon={2}, Weight={3}, Card={4}, Target={5}, From={6}, To={7}, Controller={8}, Value={9}, Chain={10}, Direct={11}, Final={12}, CurrentMessage={13}, Suppressed={14}",
                evt.Kind,
                evt.MoveKind,
                evt.SummonKind,
                evt.Weight,
                GetDebugCardDescription(evt.Card),
                GetDebugCardDescription(evt.TargetCard),
                GetDebugGpsDescription(evt.From),
                GetDebugGpsDescription(evt.To),
                evt.Controller,
                evt.Value,
                evt.ChainIndex,
                evt.Direct,
                evt.Final,
                Program.instance?.ocgcore == null ? "<none>" : Program.instance.ocgcore.currentMessage.ToString(),
                suppressed);
        }

        private void LogSummonPresentationProfile(
            DuelPresentationEvent evt,
            QuestSummonPresentationProfileData profile)
        {
            if ((!QuestRuntimeDebugSettings.EventLog && !QuestRuntimeDebugSettings.VerboseDiagnostics)
                || evt == null
                || profile == null)
                return;

            Debug.LogFormat(
                "Quest summon presentation. Kind={0}, GeometryScale={1:F2}, DurationScale={2:F2}, Pulse={3:F2}, Haptic={4:F2}, Transients={5}, Anchor={6}",
                evt.SummonKind,
                profile.GeometryScale,
                profile.DurationScale,
                profile.PulseSize,
                profile.HapticScale,
                presentationTransients.Count,
                ResolveCardWorldPoint(evt.Card));
        }

        private static string GetDebugCardDescription(GameCard card)
        {
            if (card == null)
                return "<none>";

            try
            {
                var data = card.GetData();
                if (data == null)
                    return "<data-null>";
                return data.Id + ":" + data.Name;
            }
            catch (Exception ex)
            {
                return "<card-error:" + ex.GetType().Name + ">";
            }
        }

        private static string GetDebugGpsDescription(GPS gps)
        {
            if (gps == null)
                return "<none>";

            return string.Format(
                "c={0},loc=0x{1:X},seq={2},pos=0x{3:X},reason=0x{4:X}",
                gps.controller,
                gps.location,
                gps.sequence,
                gps.position,
                gps.reason);
        }

        private void PlayCardMovePresentation(DuelPresentationEvent evt)
        {
            if (evt == null)
                return;

            PlayCardProxyMove(evt);

            switch (evt.MoveKind)
            {
                case DuelPresentationMoveKind.Draw:
                    PlayMoveLine(evt, new Color(0.42f, 0.82f, 1f, 0.74f));
                    PlayPulseAt(ResolveGpsWorldPoint(evt.To, evt.Card), new Color(0.42f, 0.82f, 1f, 0.45f), evt.Weight, 0.82f);
                    break;
                case DuelPresentationMoveKind.ToField:
                    PlayPulseAt(ResolveGpsWorldPoint(evt.To, evt.Card), new Color(0.34f, 1f, 0.62f, 0.48f), evt.Weight, 1.0f);
                    break;
                case DuelPresentationMoveKind.ToHand:
                    PlayMoveLine(evt, new Color(0.70f, 0.78f, 1f, 0.52f));
                    break;
                case DuelPresentationMoveKind.Material:
                case DuelPresentationMoveKind.Released:
                    PlayMoveLine(evt, new Color(1f, 0.78f, 0.28f, 0.70f));
                    PlayCardPulse(evt.Card, new Color(1f, 0.78f, 0.28f, 0.58f), DuelPresentationWeight.Medium, 1.0f);
                    break;
            }
        }

        private void PlayCardProxyMove(DuelPresentationEvent evt, int retryCount = 0)
        {
            if (evt?.Card == null || evt.From == null || evt.To == null || proxyRoot == null)
                return;
            if (!cardProxies.TryGetValue(evt.Card, out var proxy) || proxy?.Transform == null || !proxy.Root.activeInHierarchy)
            {
                if (retryCount < 4)
                    SchedulePresentation(0.04f, () => PlayCardProxyMove(evt, retryCount + 1));
                return;
            }

            if (cardMoveTweens.TryGetValue(evt.Card, out var previousTween) && previousTween != null && previousTween.IsActive())
                previousTween.Kill(false);

            var fromWorld = ResolveGpsWorldPoint(evt.From, evt.Card);
            var targetLocal = ResolveQuestCardLocalPosition(evt.Card);
            var fromLocal = proxyRoot.InverseTransformPoint(fromWorld);
            var planarDistance = Vector3.Distance(
                new Vector3(fromLocal.x, 0f, fromLocal.z),
                new Vector3(targetLocal.x, 0f, targetLocal.z));
            var lift = Mathf.Clamp(planarDistance * 0.16f, 1.1f, 4.8f);
            var middle = Vector3.Lerp(fromLocal, targetLocal, 0.5f) + Vector3.up * lift;
            var duration = ResolveCardMoveDuration(evt.MoveKind, planarDistance);

            proxy.Transform.DOKill(false);
            proxy.Transform.localPosition = fromLocal;
            var tween = proxy.Transform
                .DOLocalPath(new[] { fromLocal, middle, targetLocal }, duration, PathType.CatmullRom, PathMode.Full3D, 12)
                .SetEase(Ease.InOutCubic)
                .OnComplete(() =>
                {
                    cardMoveTweens.Remove(evt.Card);
                    if (proxy.Transform != null)
                        proxy.Transform.localPosition = ResolveQuestCardLocalPosition(evt.Card);
                })
                .OnKill(() => cardMoveTweens.Remove(evt.Card));
            cardMoveTweens[evt.Card] = tween;
        }

        private static float ResolveCardMoveDuration(DuelPresentationMoveKind moveKind, float distance)
        {
            var duration = Mathf.Clamp(0.18f + distance * 0.012f, 0.22f, 0.62f);
            switch (moveKind)
            {
                case DuelPresentationMoveKind.Draw:
                case DuelPresentationMoveKind.ToHand:
                    return duration * 0.86f;
                case DuelPresentationMoveKind.Material:
                case DuelPresentationMoveKind.Overlay:
                    return duration * 0.78f;
                case DuelPresentationMoveKind.Destroyed:
                case DuelPresentationMoveKind.Banished:
                    return duration * 1.08f;
                default:
                    return duration;
            }
        }

        private void PlayMoveLine(DuelPresentationEvent evt, Color color)
        {
            if (evt == null)
                return;

            var from = ResolveGpsWorldPoint(evt.From, evt.Card);
            var to = ResolveGpsWorldPoint(evt.To, evt.Card);
            PlayLine(from, to, color, evt.Weight, 0.38f);
        }

        private void PlayAttackLine(DuelPresentationEvent evt)
        {
            var from = ResolveCardWorldPoint(evt.Card);
            var to = ResolveAttackTargetPoint(evt);
            var outer = evt.Final ? new Color(1f, 0.10f, 0.04f, 0.68f) : new Color(1f, 0.42f, 0.10f, 0.46f);
            var inner = evt.Final ? new Color(1f, 0.84f, 0.34f, 1f) : new Color(1f, 0.78f, 0.22f, 0.95f);
            PlayLine(from, to, outer, evt.Weight, evt.Final ? 0.72f : 0.48f, 2.8f);
            PlayLine(from, to, inner, evt.Weight, evt.Final ? 0.62f : 0.38f, 1.0f);
        }

        private void PlayAttackTargetWarning(DuelPresentationEvent evt)
        {
            if (evt == null)
                return;

            var target = ResolveAttackTargetPoint(evt);
            var color = evt.Final
                ? new Color(1f, 0.18f, 0.08f, 0.86f)
                : evt.Direct ? new Color(1f, 0.52f, 0.14f, 0.78f) : new Color(1f, 0.74f, 0.22f, 0.66f);
            var radius = evt.Final ? 4.2f : evt.Direct ? 3.3f : 2.35f;
            PlayAttackReticle(target + Vector3.up * (evt.Direct ? 0.20f : 0.12f), color, evt.Weight, radius, evt.Final ? 0.74f : 0.54f);
            PlayPulseAt(target, new Color(color.r, color.g, color.b, color.a * 0.58f), evt.Weight, evt.Final ? 1.55f : evt.Direct ? 1.28f : 1.02f);
            PlayFloatingText(
                target + Vector3.up * 0.35f,
                evt.Final ? "\u51b3\u80dc\u653b\u51fb" : evt.Direct ? "\u76f4\u63a5\u653b\u51fb" : "\u9501\u5b9a\u76ee\u6807",
                color,
                evt.Weight);
        }

        private void PlayAttackReticle(Vector3 center, Color color, DuelPresentationWeight weight, float radius, float duration)
        {
            if (presentationRoot == null)
                return;

            var ringObject = new GameObject("QuestAttackTargetReticle");
            SetQuestOverlayLayer(ringObject);
            ringObject.transform.SetParent(presentationRoot, true);
            var line = ringObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = true;
            line.positionCount = AttackReticleSegments;
            line.numCapVertices = 5;
            line.alignment = LineAlignment.View;
            var width = 0.11f * ResolveWeightScale(weight);
            line.startWidth = width;
            line.endWidth = width;
            var material = CreateMaterial("QuestAttackTargetReticleMaterial", color, true);
            line.material = material;
            RegisterPresentationTransient(ringObject, material);

            var startRadius = radius * 0.38f;
            var endRadius = radius * (weight >= DuelPresentationWeight.Heavy ? 1.12f : 1.0f);
            DOTween.Sequence()
                .Join(DOTween.To(() => 0f, t =>
                {
                    if (line == null)
                        return;

                    var currentRadius = Mathf.Lerp(startRadius, endRadius, t);
                    UpdateWorldCircleLine(line, center, currentRadius);
                    var current = color;
                    current.a = Mathf.Lerp(color.a, 0.05f, t);
                    SetMaterialColor(material, current);
                    line.startColor = current;
                    line.endColor = current;
                    var currentWidth = Mathf.Lerp(width * 1.35f, width * 0.65f, t);
                    line.startWidth = currentWidth;
                    line.endWidth = currentWidth;
                }, 1f, duration).SetEase(Ease.OutCubic))
                .OnComplete(() =>
                {
                    DestroyPresentationTransient(ringObject, material);
                });
        }

        private static void UpdateWorldCircleLine(LineRenderer line, Vector3 center, float radius)
        {
            if (line == null)
                return;

            for (var index = 0; index < line.positionCount; index += 1)
            {
                var angle = Mathf.PI * 2f * index / line.positionCount;
                line.SetPosition(index, center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
            }
        }

        private void PlayAttackCharge(DuelPresentationEvent evt)
        {
            if (evt == null)
                return;

            var point = ResolveCardWorldPoint(evt.Card);
            var color = evt.Final
                ? new Color(1f, 0.20f, 0.08f, 0.86f)
                : evt.Direct ? new Color(1f, 0.54f, 0.14f, 0.72f) : new Color(1f, 0.74f, 0.22f, 0.62f);
            PlayPulseAt(point, color, evt.Weight, evt.Final ? 1.75f : evt.Direct ? 1.36f : 1.08f);
            PlayImpactSlash(point, new Color(1f, 0.92f, 0.32f, color.a * 0.82f), evt.Weight, 90f, evt.Final ? 2.8f : 1.9f);
            PlayAttackChargePortrait(evt);
        }

        private void PlayAttackChargePortrait(DuelPresentationEvent evt)
        {
            if (evt == null || evt.Card == null)
                return;
            if (!cardProxies.TryGetValue(evt.Card, out var proxy) || proxy == null)
                return;

            var target = proxy.Portrait != null && proxy.Portrait.activeInHierarchy
                ? proxy.Portrait.transform
                : proxy.Front != null && proxy.Front.activeInHierarchy ? proxy.Front.transform : null;
            if (target == null)
                return;

            var originalLocalScale = target.localScale;
            var originalLocalPosition = target.localPosition;
            var lift = evt.Final ? 0.52f : evt.Direct ? 0.36f : 0.22f;
            var chargeScale = evt.Final ? 1.14f : evt.Direct ? 1.10f : 1.07f;

            target.DOKill(false);
            DOTween.Sequence()
                .Append(target.DOScale(originalLocalScale * chargeScale, 0.08f).SetEase(Ease.OutQuad))
                .Join(target.DOLocalMove(originalLocalPosition + Vector3.up * lift, 0.08f).SetEase(Ease.OutQuad))
                .Append(target.DOScale(originalLocalScale, 0.08f).SetEase(Ease.InQuad))
                .Join(target.DOLocalMove(originalLocalPosition, 0.08f).SetEase(Ease.InQuad))
                .OnKill(() =>
                {
                    if (target != null)
                    {
                        target.localScale = originalLocalScale;
                        target.localPosition = originalLocalPosition;
                    }
                });
        }

        private void PlayAttackProjectile(DuelPresentationEvent evt)
        {
            if (evt == null || presentationRoot == null)
                return;

            var from = ResolveCardWorldPoint(evt.Card) + Vector3.up * AttackProjectileHeight;
            var to = ResolveAttackTargetPoint(evt) + Vector3.up * AttackImpactHeight;
            if ((to - from).sqrMagnitude < 0.01f)
                return;

            var projectile = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            projectile.name = evt.Direct ? "QuestDirectAttackProjectile" : "QuestAttackProjectile";
            SetQuestOverlayLayer(projectile);
            Destroy(projectile.GetComponent<Collider>());
            projectile.transform.SetParent(presentationRoot, true);
            projectile.transform.position = from;
            projectile.transform.localScale = Vector3.one * (evt.Final ? 0.95f : evt.Direct ? 0.78f : 0.62f);

            var color = evt.Final
                ? new Color(1f, 0.30f, 0.08f, 0.92f)
                : evt.Direct ? new Color(1f, 0.58f, 0.16f, 0.84f) : new Color(1f, 0.76f, 0.24f, 0.78f);
            var material = CreateMaterial("QuestAttackProjectileMaterial", color, true);
            QuestCardProxy.ConfigureRenderer(projectile.GetComponent<MeshRenderer>(), material);
            var trail = projectile.AddComponent<TrailRenderer>();
            trail.material = material;
            trail.time = evt.Final ? AttackProjectileTrailTime * 1.55f : evt.Direct ? AttackProjectileTrailTime * 1.25f : AttackProjectileTrailTime;
            trail.startWidth = evt.Final ? 0.64f : evt.Direct ? 0.48f : 0.34f;
            trail.endWidth = 0.035f;
            trail.numCapVertices = 4;
            trail.alignment = LineAlignment.View;
            trail.autodestruct = false;
            RegisterPresentationTransient(projectile, material);

            var duration = evt.Direct ? 0.42f : 0.30f;
            var arc = Mathf.Min(4.2f, Vector3.Distance(from, to) * 0.10f);
            DOTween.Sequence()
                .Join(DOTween.To(() => 0f, t =>
                {
                    if (projectile == null)
                        return;

                    var position = Vector3.Lerp(from, to, t);
                    position.y += Mathf.Sin(t * Mathf.PI) * arc;
                    projectile.transform.position = position;
                }, 1f, duration).SetEase(Ease.InCubic))
                .Join(projectile.transform.DOScale(projectile.transform.localScale * (evt.Final ? 1.45f : 1.22f), duration).SetEase(Ease.InQuad))
                .Join(DOTween.To(() => color.a, alpha =>
                {
                    var c = color;
                    c.a = alpha;
                    SetMaterialColor(material, c);
                }, 0.12f, duration).SetEase(Ease.InQuad))
                .OnComplete(() =>
                {
                    DestroyPresentationTransient(projectile, material);
                });
        }

        private void PlayAttackPortraitLunge(DuelPresentationEvent evt)
        {
            if (evt == null || evt.Card == null)
                return;
            if (!cardProxies.TryGetValue(evt.Card, out var proxy) || proxy == null)
                return;

            var lungeTarget = proxy.Portrait != null && proxy.Portrait.activeInHierarchy
                ? proxy.Portrait.transform
                : proxy.Front != null && proxy.Front.activeInHierarchy ? proxy.Front.transform : null;
            if (lungeTarget == null)
                return;

            var from = lungeTarget.position;
            var to = ResolveAttackLungeEndpoint(evt, from);
            var direction = to - from;
            if (direction.sqrMagnitude < 0.01f)
                return;
            direction.Normalize();

            var originalLocalPosition = lungeTarget.localPosition;
            var originalLocalScale = lungeTarget.localScale;
            var distanceToTarget = Vector3.Distance(from, to);
            if (distanceToTarget < 0.35f)
                return;
            var peak = to + Vector3.up * (evt.Final ? 0.72f : 0.34f);
            var scaleBoost = evt.Final ? 1.18f : evt.Direct ? 1.12f : 1.08f;
            var rushDuration = Mathf.Clamp(distanceToTarget * 0.010f, evt.Direct ? 0.20f : 0.16f, evt.Direct ? 0.38f : 0.32f);
            var recoverDuration = Mathf.Clamp(distanceToTarget * 0.012f, 0.26f, 0.44f);

            lungeTarget.DOKill(false);
            DOTween.Sequence()
                .Append(lungeTarget.DOMove(peak, rushDuration).SetEase(Ease.OutCubic))
                .Join(lungeTarget.DOScale(originalLocalScale * scaleBoost, rushDuration).SetEase(Ease.OutQuad))
                .AppendInterval(evt.Direct ? 0.05f : 0.03f)
                .Append(lungeTarget.DOLocalMove(originalLocalPosition, recoverDuration).SetEase(Ease.OutBack))
                .Join(lungeTarget.DOScale(originalLocalScale, recoverDuration).SetEase(Ease.OutBack))
                .OnKill(() =>
                {
                    if (lungeTarget != null)
                    {
                        lungeTarget.localPosition = originalLocalPosition;
                        lungeTarget.localScale = originalLocalScale;
                    }
                });
        }

        private Vector3 ResolveAttackLungeEndpoint(DuelPresentationEvent evt, Vector3 from)
        {
            var targetPoint = ResolveAttackTargetPoint(evt) + Vector3.up * AttackImpactHeight;
            var direction = targetPoint - from;
            if (direction.sqrMagnitude < 0.0001f)
                return targetPoint;
            direction.Normalize();

            if (evt != null && evt.TargetCard != null && TryGetAttackTargetBounds(evt.TargetCard, out var bounds))
            {
                var extentAlongPath =
                    Mathf.Abs(direction.x) * bounds.extents.x
                    + Mathf.Abs(direction.y) * bounds.extents.y
                    + Mathf.Abs(direction.z) * bounds.extents.z;
                var nearSurface = bounds.center - direction * Mathf.Max(0.12f, extentAlongPath);
                var clearance = Mathf.Clamp(Mathf.Max(bounds.extents.x, bounds.extents.z) * 0.18f + 0.58f, 0.72f, 2.1f);
                var endpoint = nearSurface - direction * clearance;
                endpoint.y = Mathf.Max(endpoint.y, from.y + 0.10f);
                return endpoint;
            }

            var directClearance = evt != null && evt.Direct ? DirectAttackPortraitLungeDistance : AttackPortraitLungeDistance;
            var distance = Vector3.Distance(from, targetPoint);
            if (distance <= directClearance + 0.45f)
                return targetPoint;
            return from + direction * (distance - directClearance);
        }

        private bool TryGetAttackTargetBounds(GameCard card, out Bounds bounds)
        {
            bounds = default;
            if (card == null)
                return false;
            if (!cardProxies.TryGetValue(card, out var proxy) || proxy == null)
                return false;

            if (proxy.Portrait != null
                && proxy.Portrait.activeInHierarchy
                && proxy.PortraitRenderer != null
                && proxy.PortraitRenderer.enabled)
            {
                bounds = proxy.PortraitRenderer.bounds;
                return true;
            }

            if (proxy.Root != null && proxy.Root.activeInHierarchy && TryCollectWorldBounds(proxy.Root, out bounds))
                return true;

            return false;
        }

        private void PlayAttackImpact(DuelPresentationEvent evt)
        {
            if (evt == null)
                return;

            var point = ResolveAttackTargetPoint(evt);
            var color = evt.Final
                ? new Color(1f, 0.18f, 0.08f, 0.96f)
                : evt.Direct ? new Color(1f, 0.48f, 0.12f, 0.92f) : new Color(1f, 0.62f, 0.18f, 0.88f);
            PlayPulseAt(point, color, evt.Weight, evt.Final ? 2.4f : evt.Direct ? 2.0f : 1.55f);
            PlayImpactSlash(point, color, evt.Weight, 0f, evt.Final ? 4.2f : 3.1f);
            PlayImpactSlash(point, new Color(1f, 0.95f, 0.42f, color.a), evt.Weight, 64f, evt.Final ? 3.5f : 2.5f);
            PlayAttackReticle(point + Vector3.up * 0.10f, new Color(color.r, color.g, color.b, color.a * 0.82f), evt.Weight, evt.Final ? 4.8f : evt.Direct ? 3.8f : 2.8f, evt.Final ? 0.64f : 0.46f);
            if (evt.Direct)
                PlayFloatingText(point + Vector3.up * 0.35f, evt.Final ? "DIRECT FINAL" : "DIRECT HIT", color, evt.Weight);
        }

        private void PlayImpactSlash(Vector3 point, Color color, DuelPresentationWeight weight, float angle, float radius)
        {
            if (presentationRoot == null)
                return;

            var right = xrCamera == null ? Vector3.right : xrCamera.transform.right;
            var up = xrCamera == null ? Vector3.up : xrCamera.transform.up;
            var radians = angle * Mathf.Deg2Rad;
            var axis = (Mathf.Cos(radians) * right + Mathf.Sin(radians) * up).normalized;
            var center = point + Vector3.up * AttackImpactHeight;
            var from = center - axis * radius;
            var to = center + axis * radius;
            PlayLine(from, to, color, weight, 0.26f, 1.65f);
        }

        private void PlayAttackTargetReaction(DuelPresentationEvent evt)
        {
            if (evt == null || evt.TargetCard == null)
                return;
            if (!cardProxies.TryGetValue(evt.TargetCard, out var proxy) || proxy == null)
                return;

            var target = proxy.Portrait != null && proxy.Portrait.activeInHierarchy
                ? proxy.Portrait.transform
                : proxy.Front != null && proxy.Front.activeInHierarchy ? proxy.Front.transform : null;
            if (target == null)
                return;

            var originalLocalPosition = target.localPosition;
            var originalLocalScale = target.localScale;
            var magnitude = evt.Final ? 0.62f : 0.34f;
            var side = new Vector3(magnitude, magnitude * 0.35f, 0f);

            target.DOKill(false);
            DOTween.Sequence()
                .Append(target.DOLocalMove(originalLocalPosition + side, 0.045f).SetEase(Ease.OutQuad))
                .Append(target.DOLocalMove(originalLocalPosition - side * 0.62f, 0.055f).SetEase(Ease.InOutQuad))
                .Append(target.DOLocalMove(originalLocalPosition + side * 0.28f, 0.045f).SetEase(Ease.InOutQuad))
                .Join(target.DOScale(originalLocalScale * (evt.Final ? 1.08f : 1.04f), 0.08f).SetEase(Ease.OutQuad))
                .Append(target.DOLocalMove(originalLocalPosition, 0.11f).SetEase(Ease.OutCubic))
                .Join(target.DOScale(originalLocalScale, 0.11f).SetEase(Ease.OutCubic))
                .OnKill(() =>
                {
                    if (target != null)
                    {
                        target.localPosition = originalLocalPosition;
                        target.localScale = originalLocalScale;
                    }
                });
        }

        private void PlayCardPulse(GameCard card, Color color, DuelPresentationWeight weight, float size)
        {
            PlayPulseAt(ResolveCardWorldPoint(card), color, weight, size);
        }

        private void PlaySummonPortraitRise(GameCard card, DuelPresentationWeight weight)
        {
            if (card == null || !cardProxies.TryGetValue(card, out var proxy) || proxy == null || proxy.Portrait == null)
                return;

            StartCoroutine(PlaySummonPortraitRiseDelayed(proxy, weight));
        }

        private IEnumerator PlaySummonPortraitRiseDelayed(QuestCardProxy proxy, DuelPresentationWeight weight)
        {
            for (var frame = 0; frame < 18; frame += 1)
            {
                if (proxy == null || proxy.Portrait == null)
                    yield break;
                if (proxy.Portrait.activeInHierarchy && proxy.PortraitRenderer != null && proxy.PortraitRenderer.sharedMaterial != null)
                    break;
                yield return null;
            }

            if (proxy == null || proxy.Portrait == null || !proxy.Portrait.activeInHierarchy)
                yield break;

            var targetScale = proxy.Portrait.transform.localScale;
            var targetPosition = proxy.Portrait.transform.localPosition;
            var startScale = targetScale * 0.22f;
            var startPosition = targetPosition - new Vector3(0f, Mathf.Max(2.2f, PortraitHeight * 0.16f), 0f);
            var duration = weight >= DuelPresentationWeight.Heavy ? 0.48f : 0.34f;

            proxy.Portrait.transform.DOKill(false);
            proxy.Portrait.transform.localScale = startScale;
            proxy.Portrait.transform.localPosition = startPosition;
            DOTween.Sequence()
                .Join(proxy.Portrait.transform.DOLocalMove(targetPosition, duration).SetEase(Ease.OutCubic))
                .Join(proxy.Portrait.transform.DOScale(targetScale * (weight >= DuelPresentationWeight.Heavy ? 1.10f : 1.04f), duration * 0.72f).SetEase(Ease.OutBack))
                .Append(proxy.Portrait.transform.DOScale(targetScale, duration * 0.28f).SetEase(Ease.InOutSine));
        }

        private void PlayPulseAt(Vector3 position, Color color, DuelPresentationWeight weight, float size)
        {
            if (presentationRoot == null)
                return;

            var pulse = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pulse.name = "QuestPresentationPulse";
            SetQuestOverlayLayer(pulse);
            Destroy(pulse.GetComponent<Collider>());
            pulse.transform.SetParent(presentationRoot, true);
            pulse.transform.position = position + Vector3.up * 0.04f;
            pulse.transform.localRotation = Quaternion.identity;
            var radius = size * ResolveWeightScale(weight);
            pulse.transform.localScale = new Vector3(radius * 0.18f, 0.018f, radius * 0.18f);

            var material = CreateMaterial("QuestPresentationPulseMaterial", color, true);
            QuestCardProxy.ConfigureRenderer(pulse.GetComponent<MeshRenderer>(), material);
            RegisterPresentationTransient(pulse, material);

            var targetScale = new Vector3(radius, 0.018f, radius);
            var duration = ResolveWeightDuration(weight);
            DOTween.Sequence()
                .Join(pulse.transform.DOScale(targetScale, duration).SetEase(Ease.OutCubic))
                .Join(DOTween.To(() => color.a, alpha =>
                {
                    var c = color;
                    c.a = alpha;
                    SetMaterialColor(material, c);
                }, 0f, duration).SetEase(Ease.OutQuad))
                .OnComplete(() =>
                {
                    DestroyPresentationTransient(pulse, material);
                });
        }

        private void PlayLine(Vector3 from, Vector3 to, Color color, DuelPresentationWeight weight, float duration, float widthMultiplier = 1f)
        {
            if (presentationRoot == null || (to - from).sqrMagnitude < 0.01f)
                return;

            var lineObject = new GameObject("QuestPresentationLine");
            SetQuestOverlayLayer(lineObject);
            lineObject.transform.SetParent(presentationRoot, true);
            var line = lineObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.numCapVertices = 5;
            line.alignment = LineAlignment.View;
            line.startWidth = 0.10f * ResolveWeightScale(weight) * widthMultiplier;
            line.endWidth = 0.03f * ResolveWeightScale(weight) * widthMultiplier;
            line.SetPosition(0, from + Vector3.up * 0.32f);
            line.SetPosition(1, from + Vector3.up * 0.32f);
            var material = CreateMaterial("QuestPresentationLineMaterial", color, true);
            line.material = material;
            RegisterPresentationTransient(lineObject, material);
            var end = to + Vector3.up * 0.32f;
            DOTween.Sequence()
                .Join(DOTween.To(() => 0f, t =>
                {
                    if (line != null)
                        line.SetPosition(1, Vector3.Lerp(from + Vector3.up * 0.32f, end, t));
                }, 1f, Mathf.Max(0.12f, duration * 0.55f)).SetEase(Ease.OutCubic))
                .AppendInterval(duration * 0.35f)
                .Append(DOTween.To(() => color.a, alpha =>
                {
                    var c = color;
                    c.a = alpha;
                    SetMaterialColor(material, c);
                    if (line != null)
                    {
                        line.startColor = c;
                        line.endColor = new Color(c.r, c.g, c.b, c.a * 0.35f);
                    }
                }, 0f, duration * 0.45f))
                .OnComplete(() =>
                {
                    DestroyPresentationTransient(lineObject, material);
                });
        }

        private void PlayFloatingText(Vector3 position, string content, Color color, DuelPresentationWeight weight)
        {
            if (presentationRoot == null || string.IsNullOrEmpty(content))
                return;

            var textObject = new GameObject("QuestPresentationText");
            SetQuestOverlayLayer(textObject);
            textObject.transform.SetParent(presentationRoot, true);
            textObject.transform.position = position + Vector3.up * (1.4f + ResolveWeightScale(weight) * 0.18f);
            textObject.transform.localScale = Vector3.one * (0.58f * ResolveWeightScale(weight));
            var text = textObject.AddComponent<TextMeshPro>();
            text.alignment = TextAlignmentOptions.Center;
            text.fontSize = 3.6f;
            text.fontStyle = FontStyles.Bold;
            text.enableWordWrapping = false;
            text.text = content;
            text.color = color;
            text.outlineWidth = 0.24f;
            text.outlineColor = new Color(0f, 0f, 0f, 0.95f);
            FaceTextToCamera(textObject.transform);
            RegisterPresentationTransient(textObject, null);

            var startColor = color;
            var duration = 0.85f + ResolveWeightScale(weight) * 0.12f;
            DOTween.Sequence()
                .Join(textObject.transform.DOMove(textObject.transform.position + Vector3.up * (0.95f * ResolveWeightScale(weight)), duration).SetEase(Ease.OutCubic))
                .Join(DOTween.To(() => startColor.a, alpha =>
                {
                    var c = startColor;
                    c.a = alpha;
                    if (text != null)
                        text.color = c;
                }, 0f, duration).SetEase(Ease.InQuad))
                .OnComplete(() =>
                {
                    DestroyPresentationTransient(textObject, null);
                });
        }

        private void RegisterPresentationTransient(GameObject root, Material material)
        {
            if (root == null)
                return;

            CleanupPresentationTransients();
            presentationTransients.Add(new PresentationTransient(root, material));
            while (presentationTransients.Count > MaxPresentationTransients)
                DestroyPresentationTransient(presentationTransients[0]);
        }

        private void DestroyPresentationTransient(GameObject root, Material material)
        {
            for (var i = presentationTransients.Count - 1; i >= 0; i -= 1)
            {
                var transient = presentationTransients[i];
                if (transient != null && transient.Root == root)
                    presentationTransients.RemoveAt(i);
            }

            KillPresentationTweenTargets(root);
            if (material != null)
                Destroy(material);
            if (root != null)
                Destroy(root);
        }

        private void DestroyPresentationTransient(PresentationTransient transient)
        {
            if (transient == null)
                return;

            presentationTransients.Remove(transient);
            KillPresentationTweenTargets(transient.Root);
            if (transient.Material != null)
                Destroy(transient.Material);
            if (transient.Root != null)
                Destroy(transient.Root);
        }

        private static void KillPresentationTweenTargets(GameObject root)
        {
            if (root == null)
                return;

            foreach (var transform in root.GetComponentsInChildren<Transform>(true))
                if (transform != null)
                    transform.DOKill(false);
        }

        private void ClearPresentationTransients()
        {
            for (var i = presentationTransients.Count - 1; i >= 0; i -= 1)
                DestroyPresentationTransient(presentationTransients[i]);
            presentationTransients.Clear();
        }

        private void CleanupPresentationTransients()
        {
            for (var i = presentationTransients.Count - 1; i >= 0; i -= 1)
            {
                var transient = presentationTransients[i];
                if (transient == null)
                {
                    presentationTransients.RemoveAt(i);
                    continue;
                }

                if (transient.Root == null)
                {
                    if (transient.Material != null)
                        Destroy(transient.Material);
                    presentationTransients.RemoveAt(i);
                }
            }
        }

        private void PlayDamageText(int player, int signedValue, DuelPresentationWeight weight)
        {
            var local = new Vector3(player == 0 ? -24f : 24f, 2.2f, player == 0 ? -18f : 18f);
            var position = worldAnchor.TransformPoint(local);
            var color = signedValue < 0 ? new Color(1f, 0.24f, 0.18f, 1f) : new Color(0.36f, 1f, 0.50f, 1f);
            var prefix = signedValue < 0 ? "-" : "+";
            PlayFloatingText(position, prefix + Mathf.Abs(signedValue), color, weight);
            PlayPulseAt(position, color, weight, signedValue < 0 ? 1.7f : 1.2f);
        }

        private void PlayPhaseText(int player, DuelPhase phase)
        {
            var local = new Vector3(player == 0 ? -13f : 13f, 2.0f, player == 0 ? -8f : 8f);
            PlayFloatingText(worldAnchor.TransformPoint(local), GetPhasePresentationName(phase), new Color(0.72f, 0.92f, 1f, 1f), DuelPresentationWeight.Light);
        }

        private Vector3 ResolveAttackTargetPoint(DuelPresentationEvent evt)
        {
            if (evt != null && evt.TargetCard != null)
                return ResolveCardWorldPoint(evt.TargetCard);

            var controller = evt == null ? 0 : evt.Controller;
            var local = controller == 0 ? new Vector3(0f, TableCardY, 31f) : new Vector3(0f, TableCardY, -31f);
            return worldAnchor == null ? local : worldAnchor.TransformPoint(local);
        }

        private Vector3 ResolveCardWorldPoint(GameCard card)
        {
            if (TryGetCardWorldPoint(card, out var position))
                return position;
            if (card != null && card.p != null)
                return ResolveGpsWorldPoint(card.p, card);
            return worldAnchor == null ? Vector3.zero : worldAnchor.TransformPoint(new Vector3(0f, TableCardY, 0f));
        }

        private bool TryGetCardWorldPoint(GameCard card, out Vector3 position)
        {
            position = default;
            if (card == null)
                return false;

            if (cardProxies.TryGetValue(card, out var proxy) && proxy != null && proxy.Root != null && proxy.Root.activeInHierarchy)
            {
                // Presentation effects belong to the physical card on the table. The proxy also
                // contains a human-scale portrait and HUD, so renderer bounds would lift effects
                // into the portrait or outside the player's view.
                position = proxy.Transform.TransformPoint(new Vector3(0f, CardThickness + 0.08f, 0f));
                return true;
            }

            if (card.p == null || worldAnchor == null)
                return false;

            position = ResolveGpsWorldPoint(card.p, card);
            return true;
        }

        private Vector3 ResolveGpsWorldPoint(GPS gps, GameCard card)
        {
            if (gps == null)
                return ResolveCardWorldPoint(card);

            var local = ResolveQuestGpsLocalPosition(gps, card);
            return worldAnchor == null ? local : worldAnchor.TransformPoint(local);
        }

        private Vector3 ResolveQuestGpsLocalPosition(GPS gps, GameCard card)
        {
            if (gps == null)
                return Vector3.zero;

            var position = ScaleQuestBoardPosition(GameCard.GetCardPosition(gps, card, card == null ? null : card.overlayParent));
            if ((gps.location & (uint)CardLocation.Hand) > 0)
            {
                return ResolveQuestHandLocalPosition(gps);
            }

            if ((gps.location & (uint)(CardLocation.Deck | CardLocation.Extra)) > 0)
            {
                position.y = PileCardY;
                return position;
            }

            if ((gps.location & (uint)(CardLocation.Grave | CardLocation.Removed)) > 0)
            {
                position.y = TableCardY + Mathf.Clamp((int)gps.sequence, 0, 8) * 0.035f;
                return position;
            }

            if ((gps.location & (uint)CardLocation.Overlay) > 0)
            {
                position.y = TableCardY + 0.05f + Mathf.Clamp(gps.position, 0, 8) * 0.025f;
                return position;
            }

            position.y = TableCardY;
            return position;
        }

        private bool ShouldSuppressDuplicateSummon(DuelPresentationEvent evt)
        {
            if (evt == null || evt.Card == null)
                return false;

            var key = string.Concat(evt.Card.GetHashCode(), evt.SummonKind);
            var now = Time.unscaledTime;
            if (recentSummonPresentations.TryGetValue(key, out var previous) && now - previous < SummonDuplicateWindow)
                return true;
            recentSummonPresentations[key] = now;
            return false;
        }

        private void PlayStagedSummonPresentation(DuelPresentationEvent evt, Color color, float pulseSize, QuestSummonPresentationProfileData profile)
        {
            if (evt == null || evt.Card == null)
                return;

            var durationScale = (profile == null ? 1f : profile.DurationScale) * 1.85f;
            var geometryScale = (profile == null ? 1f : profile.GeometryScale) * 1.35f;
            var secondary = profile == null ? color : profile.ResolveSecondaryColor(color);
            var effectPoint = ResolveCardWorldPoint(evt.Card) + Vector3.up * (1.65f * geometryScale);
            PlaySummonWorldGate(effectPoint, color, secondary, evt.Weight, geometryScale, durationScale);
            PlaySummonMaterialConvergence(effectPoint, color, secondary, evt.Weight, geometryScale, 0.86f * durationScale);
            PlaySummonSignature(evt, color, profile);
            SendPresentationHaptic(DuelPresentationWeight.Light, evt.Controller, 0.55f);

            SchedulePresentation(0.32f * durationScale, () =>
            {
                PlayCardPulse(evt.Card, color, evt.Weight, pulseSize);
                PlaySummonCoreFlare(ResolveCardWorldPoint(evt.Card) + Vector3.up * (1.25f * geometryScale), secondary, evt.Weight, 0.44f * durationScale, geometryScale);
            });
            SchedulePresentation(0.76f * durationScale, () =>
            {
                PlaySummonPortraitRise(evt.Card, evt.Weight);
                PlayFloatingText(ResolveCardWorldPoint(evt.Card), GetSummonPresentationName(evt.SummonKind), color, evt.Weight);
                SendPresentationHaptic(evt.Weight, evt.Controller, profile == null ? 1f : profile.HapticScale);
            });

        }

        private void PlaySummonWorldGate(Vector3 center, Color primary, Color secondary, DuelPresentationWeight weight, float geometryScale, float durationScale)
        {
            if (presentationRoot == null)
                return;

            var root = new GameObject(nameof(PlaySummonWorldGate));
            SetQuestOverlayLayer(root);
            root.transform.SetParent(presentationRoot, true);
            var material = CreateMaterial(nameof(PlaySummonWorldGate), primary, false);
            RegisterPresentationTransient(root, material);
            var scale = ResolveWeightScale(weight) * geometryScale;
            var halfWidth = 2.8f * scale;
            var halfDepth = 2.1f * scale;
            var height = 5.2f * scale;
            var offsets = new[]
            {
                new Vector3(-halfWidth, 0f, -halfDepth),
                new Vector3(halfWidth, 0f, -halfDepth),
                new Vector3(-halfWidth, 0f, halfDepth),
                new Vector3(halfWidth, 0f, halfDepth)
            };

            foreach (var offset in offsets)
            {
                var pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                SetQuestOverlayLayer(pillar);
                Destroy(pillar.GetComponent<Collider>());
                pillar.transform.SetParent(root.transform, true);
                pillar.transform.position = center + offset + Vector3.up * (height * 0.5f);
                pillar.transform.localScale = new Vector3(0.18f * scale, height, 0.18f * scale);
                QuestCardProxy.ConfigureRenderer(pillar.GetComponent<MeshRenderer>(), material);
            }

            var crown = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SetQuestOverlayLayer(crown);
            Destroy(crown.GetComponent<Collider>());
            crown.transform.SetParent(root.transform, true);
            crown.transform.position = center + Vector3.up * height;
            crown.transform.localScale = new Vector3(halfWidth * 2f, 0.16f * scale, 0.22f * scale);
            QuestCardProxy.ConfigureRenderer(crown.GetComponent<MeshRenderer>(), material);

            DOTween.Sequence().Join(DOTween.To(() => 0f, t =>
            {
                var pulse = 0.72f + Mathf.Sin(t * Mathf.PI * 6f) * 0.28f;
                SetMaterialColor(material, Color.Lerp(primary, secondary, t) * pulse);
                root.transform.localScale = Vector3.one * Mathf.Lerp(0.15f, 1f, Mathf.Clamp01(t * 2.5f));
            }, 1f, 1.35f * durationScale).SetEase(Ease.OutCubic))
                .OnComplete(() => DestroyPresentationTransient(root, material));
        }

        private void PlaySummonMaterialConvergence(Vector3 center, Color primary, Color secondary, DuelPresentationWeight weight, float geometryScale, float duration)
        {
            if (presentationRoot == null)
                return;

            var root = new GameObject(nameof(PlaySummonMaterialConvergence));
            SetQuestOverlayLayer(root);
            root.transform.SetParent(presentationRoot, true);
            var material = CreateSummonMaterial(nameof(PlaySummonMaterialConvergence), primary);
            RegisterPresentationTransient(root, material);
            const int count = 8;
            var motes = new Transform[count];
            var weightScale = ResolveWeightScale(weight);
            var radius = 4.8f * geometryScale * weightScale;
            for (var i = 0; i < count; i += 1)
            {
                var mote = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                SetQuestOverlayLayer(mote);
                Destroy(mote.GetComponent<Collider>());
                mote.transform.SetParent(root.transform, true);
                QuestCardProxy.ConfigureRenderer(mote.GetComponent<MeshRenderer>(), material);
                motes[i] = mote.transform;
            }

            DOTween.Sequence().Join(DOTween.To(() => 0f, t =>
            {
                var eased = Mathf.SmoothStep(0f, 1f, t);
                for (var i = 0; i < motes.Length; i += 1)
                {
                    var angle = Mathf.PI * 2f * i / motes.Length + t * Mathf.PI * 1.5f;
                    var start = center + new Vector3(Mathf.Cos(angle) * radius, 0.55f + (i % 3) * 0.72f * geometryScale, Mathf.Sin(angle) * radius);
                    motes[i].position = Vector3.Lerp(start, center + Vector3.up * (0.75f * geometryScale), eased);
                    motes[i].localScale = Vector3.one * Mathf.Lerp(0.22f, 0.08f, eased) * geometryScale * weightScale;
                }
                var current = Color.Lerp(primary, secondary, t);
                current.a = Mathf.Lerp(primary.a, 0f, t);
                SetMaterialColor(material, current);
            }, 1f, Mathf.Max(0.32f, duration)).SetEase(Ease.InCubic))
                .OnComplete(() => DestroyPresentationTransient(root, material));
        }

        private void PlaySummonSignature(
            DuelPresentationEvent evt,
            Color color,
            QuestSummonPresentationProfileData profile)
        {
            if (evt == null)
                return;

            var point = ResolveCardWorldPoint(evt.Card);
            var scale = ResolveWeightScale(evt.Weight);
            var geometryScale = profile == null ? 1f : profile.GeometryScale;
            var durationScale = profile == null ? 1f : profile.DurationScale;
            var secondaryColor = profile == null
                ? color
                : profile.ResolveSecondaryColor(color);
            switch (evt.SummonKind)
            {
                case DuelPresentationSummonKind.Fusion:
                    PlaySummonExpandingRing(point, color, evt.Weight, 3.6f * geometryScale, 0.72f * durationScale, 0.10f);
                    PlaySummonHelix(point, color, evt.Weight, true, geometryScale, durationScale);
                    PlaySummonHelix(point, secondaryColor, evt.Weight, false, geometryScale, durationScale);
                    PlaySummonCoreFlare(point, secondaryColor, evt.Weight, 0.42f * durationScale, geometryScale);
                    break;
                case DuelPresentationSummonKind.Synchro:
                    PlaySummonExpandingRing(point, color, evt.Weight, 3.0f * geometryScale, 0.58f * durationScale, 0.12f);
                    PlaySummonExpandingRing(point, secondaryColor, evt.Weight, 4.4f * geometryScale, 0.68f * durationScale, 1.25f * geometryScale);
                    PlaySummonVerticalBeam(point, secondaryColor, evt.Weight, 8.4f * scale * geometryScale, 0.62f * durationScale);
                    PlaySynchroTuningStars(point, secondaryColor, evt.Weight, geometryScale, durationScale);
                    break;
                case DuelPresentationSummonKind.Xyz:
                    PlaySummonExpandingRing(point, new Color(0.08f, 0.06f, 0.14f, 0.82f), evt.Weight, 4.2f * geometryScale, 0.74f * durationScale, 0.08f);
                    PlayXyzOrbitRing(point, color, evt.Weight, 3.8f * geometryScale, new Vector3(1f, 0f, 0f), new Vector3(0f, 0.28f, 1f), 0f, durationScale);
                    PlayXyzOrbitRing(point, secondaryColor, evt.Weight, 3.2f * geometryScale, new Vector3(0.78f, 0.18f, 0.30f), new Vector3(-0.18f, 0.38f, 0.92f), 1.3f, durationScale);
                    PlayXyzOrbitingMotes(point, color, evt.Weight, geometryScale, durationScale);
                    break;
                case DuelPresentationSummonKind.Link:
                    PlaySummonExpandingRing(point, color, evt.Weight, 3.3f * geometryScale, 0.62f * durationScale, 0.11f);
                    PlayLinkCircuitHex(point, color, evt.Weight, geometryScale, durationScale);
                    PlayLinkCircuitSpokes(point, secondaryColor, evt.Weight, geometryScale, durationScale);
                    PlaySummonCoreFlare(point, secondaryColor, evt.Weight, 0.34f * durationScale, geometryScale);
                    break;
                case DuelPresentationSummonKind.Ritual:
                    PlaySummonExpandingRing(point, color, evt.Weight, 3.3f * geometryScale, 0.72f * durationScale, 0.10f);
                    PlaySummonExpandingRing(point, secondaryColor, evt.Weight, 2.2f * geometryScale, 0.62f * durationScale, 0.58f * geometryScale);
                    PlayRitualGlyph(point, color, evt.Weight, geometryScale, durationScale);
                    PlaySummonVerticalBeam(point, secondaryColor, evt.Weight, 6.6f * scale * geometryScale, 0.54f * durationScale);
                    break;
                case DuelPresentationSummonKind.Pendulum:
                    PlayPendulumGate(point, color, secondaryColor, evt.Weight, geometryScale, durationScale);
                    PlaySummonExpandingRing(point, color, evt.Weight, 3.6f * geometryScale, 0.68f * durationScale, 0.12f);
                    PlaySummonCoreFlare(point, secondaryColor, evt.Weight, 0.36f * durationScale, geometryScale);
                    break;
                case DuelPresentationSummonKind.Tribute:
                    PlayPulseAt(point, color, evt.Weight, 2.0f * geometryScale);
                    PlaySummonVerticalBeam(point, secondaryColor, evt.Weight, 5.2f * scale * geometryScale, 0.44f * durationScale);
                    break;
                case DuelPresentationSummonKind.Flip:
                    PlayImpactSlash(point, color, evt.Weight, 90f, 2.0f * geometryScale);
                    break;
            }
        }

        private void PlaySummonExpandingRing(Vector3 center, Color color, DuelPresentationWeight weight, float radius, float duration, float heightOffset)
        {
            if (presentationRoot == null)
                return;

            var line = CreatePresentationLine(
                "QuestSummonRing",
                color,
                0.105f * ResolveWeightScale(weight),
                SummonCircleSegments,
                true,
                out var lineObject,
                out var material);
            var worldCenter = center + Vector3.up * heightOffset;
            var startRadius = radius * 0.22f * ResolveWeightScale(weight);
            var endRadius = radius * ResolveWeightScale(weight);
            var startColor = color;
            duration = Mathf.Max(0.18f, duration);

            DOTween.Sequence()
                .Join(DOTween.To(() => 0f, t =>
                {
                    if (line == null)
                        return;

                    var currentRadius = Mathf.Lerp(startRadius, endRadius, t);
                    UpdateWorldCircleLine(line, worldCenter, currentRadius);
                    var current = startColor;
                    current.a = Mathf.Lerp(startColor.a, 0f, t);
                    line.startColor = current;
                    line.endColor = current;
                    SetMaterialColor(material, current);
                    var width = Mathf.Lerp(0.16f, 0.055f, t) * ResolveWeightScale(weight);
                    line.startWidth = width;
                    line.endWidth = width;
                }, 1f, duration).SetEase(Ease.OutCubic))
                .OnComplete(() => DestroyPresentationTransient(lineObject, material));
        }

        private void PlaySummonHelix(
            Vector3 center,
            Color color,
            DuelPresentationWeight weight,
            bool clockwise,
            float geometryScale,
            float durationScale)
        {
            if (presentationRoot == null)
                return;

            var line = CreatePresentationLine(
                clockwise ? "QuestFusionHelixA" : "QuestFusionHelixB",
                color,
                0.085f * ResolveWeightScale(weight),
                SummonHelixSegments,
                false,
                out var lineObject,
                out var material);
            var startColor = color;
            var duration = (SummonSignatureBaseDuration + ResolveWeightScale(weight) * 0.08f) * durationScale;
            var sign = clockwise ? 1f : -1f;
            var turns = 2.35f;
            var maxHeight = 6.8f * ResolveWeightScale(weight) * geometryScale;
            var startRadius = 4.4f * ResolveWeightScale(weight) * geometryScale;
            var endRadius = 0.75f * ResolveWeightScale(weight) * geometryScale;

            DOTween.Sequence()
                .Join(DOTween.To(() => 0f, t =>
                {
                    if (line == null)
                        return;

                    var spin = t * Mathf.PI * 2.4f * sign;
                    var radius = Mathf.Lerp(startRadius, endRadius, t);
                    for (var index = 0; index < line.positionCount; index += 1)
                    {
                        var u = index / (float)(line.positionCount - 1);
                        var taper = Mathf.Lerp(1f, 0.42f, u);
                        var angle = (u * turns * Mathf.PI * 2f * sign) + spin;
                        var local = new Vector3(
                            Mathf.Cos(angle) * radius * taper,
                            0.22f + u * maxHeight,
                            Mathf.Sin(angle) * radius * taper);
                        line.SetPosition(index, center + local);
                    }

                    var current = startColor;
                    current.a = Mathf.Lerp(startColor.a, 0.04f, t);
                    line.startColor = current;
                    line.endColor = new Color(current.r, current.g, current.b, current.a * 0.42f);
                    SetMaterialColor(material, current);
                }, 1f, duration).SetEase(Ease.InOutCubic))
                .OnComplete(() => DestroyPresentationTransient(lineObject, material));
        }

        private void PlaySummonVerticalBeam(Vector3 center, Color color, DuelPresentationWeight weight, float height, float duration)
        {
            if (presentationRoot == null)
                return;

            var line = CreatePresentationLine(
                "QuestSummonVerticalBeam",
                color,
                0.20f * ResolveWeightScale(weight),
                2,
                false,
                out var lineObject,
                out var material);
            var start = center + Vector3.up * 0.16f;
            var end = center + Vector3.up * Mathf.Max(1f, height);
            var startColor = color;
            line.SetPosition(0, start);
            line.SetPosition(1, end);

            DOTween.Sequence()
                .Join(DOTween.To(() => 0f, t =>
                {
                    if (line == null)
                        return;

                    var current = startColor;
                    current.a = Mathf.Lerp(startColor.a, 0f, t);
                    SetMaterialColor(material, current);
                    line.startColor = current;
                    line.endColor = new Color(current.r, current.g, current.b, current.a * 0.18f);
                    var width = Mathf.Lerp(0.34f, 0.04f, t) * ResolveWeightScale(weight);
                    line.startWidth = width;
                    line.endWidth = width * 0.42f;
                }, 1f, Mathf.Max(0.16f, duration)).SetEase(Ease.OutQuad))
                .OnComplete(() => DestroyPresentationTransient(lineObject, material));
        }

        private void PlaySummonCoreFlare(
            Vector3 center,
            Color color,
            DuelPresentationWeight weight,
            float duration,
            float geometryScale)
        {
            if (presentationRoot == null)
                return;

            var flare = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flare.name = "QuestSummonCoreFlare";
            SetQuestOverlayLayer(flare);
            Destroy(flare.GetComponent<Collider>());
            flare.transform.SetParent(presentationRoot, true);
            flare.transform.position = center + Vector3.up * 0.55f;
            flare.transform.localScale = Vector3.one * (0.35f * ResolveWeightScale(weight) * geometryScale);

            var material = CreateSummonMaterial("QuestSummonCoreFlareMaterial", color);
            QuestCardProxy.ConfigureRenderer(flare.GetComponent<MeshRenderer>(), material);
            RegisterPresentationTransient(flare, material);

            var startScale = flare.transform.localScale;
            DOTween.Sequence()
                .Join(flare.transform.DOScale(startScale * 5.4f, Mathf.Max(0.12f, duration)).SetEase(Ease.OutCubic))
                .Join(DOTween.To(() => color.a, alpha =>
                {
                    var current = color;
                    current.a = alpha;
                    SetMaterialColor(material, current);
                }, 0f, Mathf.Max(0.12f, duration)).SetEase(Ease.OutQuad))
                .OnComplete(() => DestroyPresentationTransient(flare, material));
        }

        private void PlaySynchroTuningStars(
            Vector3 center,
            Color color,
            DuelPresentationWeight weight,
            float geometryScale,
            float durationScale)
        {
            if (presentationRoot == null)
                return;

            var root = new GameObject("QuestSynchroTuningStars");
            SetQuestOverlayLayer(root);
            root.transform.SetParent(presentationRoot, true);
            var material = CreateSummonMaterial("QuestSynchroTuningStarMaterial", color);
            RegisterPresentationTransient(root, material);

            const int count = 8;
            var motes = new Transform[count];
            var radius = 3.6f * ResolveWeightScale(weight) * geometryScale;
            for (var i = 0; i < count; i += 1)
            {
                var mote = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                mote.name = "QuestSynchroTuningStar";
                SetQuestOverlayLayer(mote);
                Destroy(mote.GetComponent<Collider>());
                mote.transform.SetParent(root.transform, true);
                mote.transform.localScale = Vector3.one * (0.28f * ResolveWeightScale(weight) * geometryScale);
                QuestCardProxy.ConfigureRenderer(mote.GetComponent<MeshRenderer>(), material);
                motes[i] = mote.transform;
            }

            DOTween.Sequence()
                .Join(DOTween.To(() => 0f, t =>
                {
                    for (var i = 0; i < motes.Length; i += 1)
                    {
                        var mote = motes[i];
                        if (mote == null)
                            continue;

                        var angle = (Mathf.PI * 2f * i / motes.Length) + t * Mathf.PI * 2f;
                        var currentRadius = Mathf.Lerp(radius, radius * 0.26f, t);
                        mote.position = center + new Vector3(
                            Mathf.Cos(angle) * currentRadius,
                            0.42f + Mathf.Sin(t * Mathf.PI) * 3.2f * ResolveWeightScale(weight) * geometryScale + i * 0.10f,
                            Mathf.Sin(angle) * currentRadius);
                    }

                    var current = color;
                    current.a = Mathf.Lerp(color.a, 0f, t);
                    SetMaterialColor(material, current);
                }, 1f, 0.78f * durationScale).SetEase(Ease.InOutCubic))
                .OnComplete(() => DestroyPresentationTransient(root, material));
        }

        private void PlayXyzOrbitRing(
            Vector3 center,
            Color color,
            DuelPresentationWeight weight,
            float radius,
            Vector3 axisA,
            Vector3 axisB,
            float phase,
            float durationScale)
        {
            if (presentationRoot == null)
                return;

            var line = CreatePresentationLine(
                "QuestXyzOrbitRing",
                color,
                0.095f * ResolveWeightScale(weight),
                SummonCircleSegments,
                true,
                out var lineObject,
                out var material);
            axisA = axisA.sqrMagnitude < 0.001f ? Vector3.right : axisA.normalized;
            axisB = axisB.sqrMagnitude < 0.001f ? Vector3.forward : axisB.normalized;
            var startColor = color;
            radius *= ResolveWeightScale(weight);

            DOTween.Sequence()
                .Join(DOTween.To(() => 0f, t =>
                {
                    if (line == null)
                        return;

                    var spin = phase + t * Mathf.PI * 2.8f;
                    var currentRadius = Mathf.Lerp(radius * 0.62f, radius, Mathf.Sin(t * Mathf.PI));
                    UpdateOrientedCircleLine(line, center + Vector3.up * 0.62f, axisA, axisB, currentRadius, spin);
                    var current = startColor;
                    current.a = Mathf.Lerp(startColor.a, 0.04f, t);
                    line.startColor = current;
                    line.endColor = current;
                    SetMaterialColor(material, current);
                }, 1f, 0.86f * durationScale).SetEase(Ease.InOutCubic))
                .OnComplete(() => DestroyPresentationTransient(lineObject, material));
        }

        private void PlayXyzOrbitingMotes(
            Vector3 center,
            Color color,
            DuelPresentationWeight weight,
            float geometryScale,
            float durationScale)
        {
            if (presentationRoot == null)
                return;

            var root = new GameObject("QuestXyzOrbitingMotes");
            SetQuestOverlayLayer(root);
            root.transform.SetParent(presentationRoot, true);
            var material = CreateSummonMaterial("QuestXyzOrbitingMoteMaterial", color);
            RegisterPresentationTransient(root, material);

            const int count = 5;
            var motes = new Transform[count];
            for (var i = 0; i < count; i += 1)
            {
                var mote = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                mote.name = "QuestXyzOverlayMote";
                SetQuestOverlayLayer(mote);
                Destroy(mote.GetComponent<Collider>());
                mote.transform.SetParent(root.transform, true);
                mote.transform.localScale = Vector3.one * (0.34f * ResolveWeightScale(weight) * geometryScale);
                QuestCardProxy.ConfigureRenderer(mote.GetComponent<MeshRenderer>(), material);
                motes[i] = mote.transform;
            }

            var radius = 3.8f * ResolveWeightScale(weight) * geometryScale;
            DOTween.Sequence()
                .Join(DOTween.To(() => 0f, t =>
                {
                    for (var i = 0; i < motes.Length; i += 1)
                    {
                        var mote = motes[i];
                        if (mote == null)
                            continue;

                        var angle = Mathf.PI * 2f * (i / (float)motes.Length) + t * Mathf.PI * 3.6f;
                        var y = 0.45f + (Mathf.Sin(angle * 1.7f + t * Mathf.PI) * 0.55f + Mathf.Sin(t * Mathf.PI) * 1.2f) * geometryScale;
                        mote.position = center + new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
                    }

                    var current = color;
                    current.a = Mathf.Lerp(color.a, 0f, t);
                    SetMaterialColor(material, current);
                }, 1f, 0.82f * durationScale).SetEase(Ease.InOutCubic))
                .OnComplete(() => DestroyPresentationTransient(root, material));
        }

        private void PlayLinkCircuitHex(
            Vector3 center,
            Color color,
            DuelPresentationWeight weight,
            float geometryScale,
            float durationScale)
        {
            if (presentationRoot == null)
                return;

            var line = CreatePresentationLine(
                "QuestLinkCircuitHex",
                color,
                0.105f * ResolveWeightScale(weight),
                6,
                true,
                out var lineObject,
                out var material);
            var startColor = color;
            var radius = 4.1f * ResolveWeightScale(weight) * geometryScale;
            var y = 0.20f;

            DOTween.Sequence()
                .Join(DOTween.To(() => 0f, t =>
                {
                    if (line == null)
                        return;

                    var currentRadius = Mathf.Lerp(radius * 0.28f, radius, t);
                    var rotation = t * Mathf.PI * 0.66f + Mathf.PI / 6f;
                    for (var i = 0; i < line.positionCount; i += 1)
                    {
                        var angle = Mathf.PI * 2f * i / line.positionCount + rotation;
                        line.SetPosition(i, center + new Vector3(Mathf.Cos(angle) * currentRadius, y, Mathf.Sin(angle) * currentRadius));
                    }

                    var current = startColor;
                    current.a = Mathf.Lerp(startColor.a, 0.05f, t);
                    line.startColor = current;
                    line.endColor = current;
                    SetMaterialColor(material, current);
                }, 1f, 0.72f * durationScale).SetEase(Ease.OutCubic))
                .OnComplete(() => DestroyPresentationTransient(lineObject, material));
        }

        private void PlayLinkCircuitSpokes(
            Vector3 center,
            Color color,
            DuelPresentationWeight weight,
            float geometryScale,
            float durationScale)
        {
            var radius = 4.25f * ResolveWeightScale(weight) * geometryScale;
            for (var i = 0; i < 6; i += 1)
            {
                var angle = Mathf.PI * 2f * i / 6f + Mathf.PI / 6f;
                var from = center + new Vector3(Mathf.Cos(angle) * radius, 0.30f, Mathf.Sin(angle) * radius);
                var to = center + new Vector3(Mathf.Cos(angle) * 0.72f * geometryScale, 0.56f, Mathf.Sin(angle) * 0.72f * geometryScale);
                PlayLine(from, to, color, weight, 0.46f * durationScale, 0.92f);
            }
        }

        private void PlayRitualGlyph(
            Vector3 center,
            Color color,
            DuelPresentationWeight weight,
            float geometryScale,
            float durationScale)
        {
            var radius = 3.2f * ResolveWeightScale(weight) * geometryScale;
            for (var i = 0; i < 8; i += 1)
            {
                var angle = Mathf.PI * 2f * i / 8f;
                var inner = center + new Vector3(Mathf.Cos(angle) * radius * 0.42f, 0.24f, Mathf.Sin(angle) * radius * 0.42f);
                var outer = center + new Vector3(Mathf.Cos(angle) * radius, 0.24f, Mathf.Sin(angle) * radius);
                PlayLine(inner, outer, color, weight, 0.50f * durationScale, 0.72f);
            }
        }

        private void PlayPendulumGate(
            Vector3 center,
            Color leftColor,
            Color rightColor,
            DuelPresentationWeight weight,
            float geometryScale,
            float durationScale)
        {
            if (presentationRoot == null)
                return;

            var scale = ResolveWeightScale(weight);
            var right = worldAnchor == null ? Vector3.right : worldAnchor.TransformDirection(Vector3.right).normalized;
            var leftBase = center - right * (4.5f * scale * geometryScale);
            var rightBase = center + right * (4.5f * scale * geometryScale);
            PlaySummonGatePillar(leftBase, leftColor, weight, geometryScale, durationScale);
            PlaySummonGatePillar(rightBase, rightColor, weight, geometryScale, durationScale);

            var apex = center + Vector3.up * (6.4f * scale * geometryScale);
            PlaySummonArc(leftBase + Vector3.up * (3.6f * scale * geometryScale), rightBase + Vector3.up * (3.6f * scale * geometryScale), apex, rightColor, weight, 0.88f * durationScale);
            PlayLine(leftBase + Vector3.up * (0.48f * scale), rightBase + Vector3.up * (0.48f * scale), leftColor, weight, 0.52f * durationScale, 0.90f);
        }

        private void PlaySummonGatePillar(
            Vector3 basePoint,
            Color color,
            DuelPresentationWeight weight,
            float geometryScale,
            float durationScale)
        {
            PlaySummonVerticalBeam(basePoint, color, weight, 6.2f * ResolveWeightScale(weight) * geometryScale, 0.74f * durationScale);
            PlaySummonExpandingRing(basePoint, color, weight, 1.15f * geometryScale, 0.56f * durationScale, 0.10f);
        }

        private void PlaySummonArc(Vector3 start, Vector3 end, Vector3 apex, Color color, DuelPresentationWeight weight, float duration)
        {
            if (presentationRoot == null)
                return;

            var line = CreatePresentationLine(
                "QuestPendulumArc",
                color,
                0.12f * ResolveWeightScale(weight),
                SummonArcSegments,
                false,
                out var lineObject,
                out var material);
            var startColor = color;

            DOTween.Sequence()
                .Join(DOTween.To(() => 0f, t =>
                {
                    if (line == null)
                        return;

                    var reveal = Mathf.Clamp01(t * 1.25f);
                    for (var i = 0; i < line.positionCount; i += 1)
                    {
                        var u = i / (float)(line.positionCount - 1);
                        var visibleU = Mathf.Min(u, reveal);
                        var a = Vector3.Lerp(start, apex, visibleU);
                        var b = Vector3.Lerp(apex, end, visibleU);
                        line.SetPosition(i, Vector3.Lerp(a, b, visibleU));
                    }

                    var current = startColor;
                    current.a = Mathf.Lerp(startColor.a, 0.02f, t);
                    SetMaterialColor(material, current);
                    line.startColor = current;
                    line.endColor = current;
                }, 1f, Mathf.Max(0.18f, duration)).SetEase(Ease.OutCubic))
                .OnComplete(() => DestroyPresentationTransient(lineObject, material));
        }

        private LineRenderer CreatePresentationLine(string name, Color color, float width, int pointCount, bool loop, out GameObject lineObject, out Material material)
        {
            lineObject = new GameObject(name);
            SetQuestOverlayLayer(lineObject);
            lineObject.transform.SetParent(presentationRoot, true);
            var line = lineObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = loop;
            line.positionCount = Mathf.Max(2, pointCount);
            line.numCapVertices = 5;
            line.alignment = LineAlignment.View;
            line.startWidth = width;
            line.endWidth = width;
            line.startColor = color;
            line.endColor = color;
            material = CreateSummonMaterial(name + "Material", color);
            line.material = material;
            RegisterPresentationTransient(lineObject, material);
            return line;
        }

        private static void UpdateOrientedCircleLine(LineRenderer line, Vector3 center, Vector3 axisA, Vector3 axisB, float radius, float rotation)
        {
            if (line == null)
                return;

            for (var index = 0; index < line.positionCount; index += 1)
            {
                var angle = Mathf.PI * 2f * index / line.positionCount + rotation;
                line.SetPosition(index, center + axisA * (Mathf.Cos(angle) * radius) + axisB * (Mathf.Sin(angle) * radius));
            }
        }

        private static Color ResolveSummonColor(DuelPresentationEvent evt)
        {
            if (evt == null)
                return new Color(0.55f, 0.95f, 1f, 0.82f);

            switch (evt.SummonKind)
            {
                case DuelPresentationSummonKind.Fusion:
                    return new Color(0.82f, 0.40f, 1f, 0.88f);
                case DuelPresentationSummonKind.Synchro:
                    return new Color(0.88f, 1f, 0.92f, 0.90f);
                case DuelPresentationSummonKind.Xyz:
                    return new Color(0.95f, 0.82f, 0.22f, 0.90f);
                case DuelPresentationSummonKind.Link:
                    return new Color(0.24f, 0.62f, 1f, 0.90f);
                case DuelPresentationSummonKind.Ritual:
                    return new Color(0.28f, 0.54f, 1f, 0.88f);
                case DuelPresentationSummonKind.Pendulum:
                    return new Color(0.38f, 1f, 0.88f, 0.88f);
                case DuelPresentationSummonKind.Tribute:
                    return new Color(1f, 0.58f, 0.18f, 0.86f);
                case DuelPresentationSummonKind.Flip:
                    return new Color(0.62f, 0.88f, 1f, 0.82f);
                case DuelPresentationSummonKind.Special:
                    return new Color(0.52f, 1f, 0.70f, 0.84f);
            }

            var card = evt.Card;
            var data = card == null ? null : card.GetData();
            if (data == null)
                return new Color(0.55f, 0.95f, 1f, 0.82f);
            if (data.HasType(CardType.Fusion))
                return new Color(0.82f, 0.40f, 1f, 0.84f);
            if (data.HasType(CardType.Synchro))
                return new Color(0.88f, 1f, 0.92f, 0.86f);
            if (data.HasType(CardType.Xyz))
                return new Color(0.95f, 0.86f, 0.30f, 0.86f);
            if (data.HasType(CardType.Link))
                return new Color(0.24f, 0.62f, 1f, 0.86f);
            if (data.HasType(CardType.Ritual))
                return new Color(0.28f, 0.54f, 1f, 0.86f);
            return new Color(0.52f, 1f, 0.70f, 0.82f);
        }

        private static float ResolveSummonPulseSize(DuelPresentationSummonKind summonKind)
        {
            switch (summonKind)
            {
                case DuelPresentationSummonKind.Fusion:
                case DuelPresentationSummonKind.Synchro:
                case DuelPresentationSummonKind.Xyz:
                case DuelPresentationSummonKind.Link:
                case DuelPresentationSummonKind.Ritual:
                case DuelPresentationSummonKind.Pendulum:
                    return 1.88f;
                case DuelPresentationSummonKind.Tribute:
                    return 1.78f;
                case DuelPresentationSummonKind.Flip:
                    return 1.38f;
                default:
                    return 1.55f;
            }
        }

        private static string GetSummonPresentationName(DuelPresentationSummonKind summonKind)
        {
            switch (summonKind)
            {
                case DuelPresentationSummonKind.Fusion:
                    return "\u878d\u5408\u53ec\u5524";
                case DuelPresentationSummonKind.Synchro:
                    return "\u540c\u8c03\u53ec\u5524";
                case DuelPresentationSummonKind.Xyz:
                    return "\u8d85\u91cf\u53ec\u5524";
                case DuelPresentationSummonKind.Link:
                    return "\u8fde\u63a5\u53ec\u5524";
                case DuelPresentationSummonKind.Ritual:
                    return "\u4eea\u5f0f\u53ec\u5524";
                case DuelPresentationSummonKind.Pendulum:
                    return "\u7075\u6446\u53ec\u5524";
                case DuelPresentationSummonKind.Tribute:
                    return "\u4e0a\u7ea7\u53ec\u5524";
                case DuelPresentationSummonKind.Flip:
                    return "\u7ffb\u8f6c\u53ec\u5524";
                case DuelPresentationSummonKind.Special:
                    return "\u7279\u6b8a\u53ec\u5524";
                default:
                    return "\u53ec\u5524";
            }
        }

        private static float ResolveWeightScale(DuelPresentationWeight weight)
        {
            switch (weight)
            {
                case DuelPresentationWeight.Finisher:
                    return 2.0f;
                case DuelPresentationWeight.Heavy:
                    return 1.55f;
                case DuelPresentationWeight.Medium:
                    return 1.18f;
                default:
                    return 0.86f;
            }
        }

        private static float ResolveWeightDuration(DuelPresentationWeight weight)
        {
            switch (weight)
            {
                case DuelPresentationWeight.Finisher:
                    return 0.95f;
                case DuelPresentationWeight.Heavy:
                    return 0.72f;
                case DuelPresentationWeight.Medium:
                    return 0.52f;
                default:
                    return 0.36f;
            }
        }

        private static string GetPhasePresentationName(DuelPhase phase)
        {
            switch (phase)
            {
                case DuelPhase.Draw:
                    return "DRAW";
                case DuelPhase.Standby:
                    return "STANDBY";
                case DuelPhase.Main1:
                    return "MAIN 1";
                case DuelPhase.BattleStart:
                case DuelPhase.BattleStep:
                case DuelPhase.Battle:
                    return "BATTLE";
                case DuelPhase.Main2:
                    return "MAIN 2";
                case DuelPhase.End:
                    return "END";
                default:
                    return phase.ToString().ToUpperInvariant();
            }
        }

        private static void SendPresentationHaptic(
            DuelPresentationWeight weight,
            int controller,
            float amplitudeScale = 1f)
        {
            var amplitude = 0.12f;
            var duration = 0.035f;
            switch (weight)
            {
                case DuelPresentationWeight.Finisher:
                    amplitude = 0.62f;
                    duration = 0.16f;
                    break;
                case DuelPresentationWeight.Heavy:
                    amplitude = 0.42f;
                    duration = 0.10f;
                    break;
                case DuelPresentationWeight.Medium:
                    amplitude = 0.24f;
                    duration = 0.06f;
                    break;
            }

            amplitude *= Mathf.Clamp(amplitudeScale, 0f, 2f);

            SendHapticImpulse(XRNode.RightHand, amplitude, duration);
            if (weight >= DuelPresentationWeight.Heavy)
                SendHapticImpulse(XRNode.LeftHand, amplitude * 0.75f, duration);
        }

        private static void SendHapticImpulse(XRNode node, float amplitude, float duration)
        {
            var device = InputDevices.GetDeviceAtXRNode(node);
            if (device.isValid)
                device.SendHapticImpulse(0u, Mathf.Clamp01(amplitude), Mathf.Max(0.01f, duration));
        }

        private static bool IsQuestVisibleCard(GameCard card)
        {
            if (card == null || card.p == null)
                return false;

            var location = card.p.location;
            if (location == 0)
                return false;
            if ((location & (uint)CardLocation.Search) > 0)
                return false;
            if ((location & (uint)CardLocation.Unknown) > 0)
                return false;
            if ((location & (uint)CardLocation.Deck) > 0)
                return false;
            if ((location & (uint)CardLocation.Extra) > 0)
                return IsQuestVisibleExtraActionCard(card);

            return (location & (uint)(CardLocation.Hand | CardLocation.Onfield | CardLocation.Grave | CardLocation.Removed | CardLocation.Overlay)) > 0;
        }

        private static bool IsQuestVisibleExtraActionCard(GameCard card)
        {
            if (card == null || card.p == null || card.buttons == null || card.buttons.Count == 0)
                return false;
            if (card.p.controller != 0)
                return false;
            if ((card.p.location & (uint)CardLocation.Extra) == 0)
                return false;

            foreach (var button in card.buttons)
                if (IsQuestSummonAction(button.type))
                    return true;
            return false;
        }

        private QuestCardProxy EnsureCardProxy(GameCard card)
        {
            if (cardProxies.TryGetValue(card, out var proxy) && proxy.Root != null)
                return proxy;

            proxy = QuestCardProxy.Create(
                card,
                proxyRoot,
                GetCardSideMaterial(),
                GetCardBackMaterial(),
                GetPlaceholderFaceMaterial(),
                GetHighlightMaterial(),
                GetActionHighlightMaterial(),
                GetTargetHighlightMaterial(),
                GetHandAccentMaterial(),
                GetPowerLabelBackplateMaterial());
            cardProxies[card] = proxy;
            return proxy;
        }

        private void UpdateCardProxy(QuestCardProxy proxy, GameCard card)
        {
            if (proxy == null || proxy.Root == null || card == null || card.p == null)
                return;

            if (!proxy.Root.activeSelf)
                proxy.Root.SetActive(true);

            proxy.Card = card;
            proxy.Hit.Card = card;
            var cardMono = proxy.Root.GetComponent<GameCardMono>();
            if (cardMono != null)
                cardMono.cookieCard = card;

            var interactionState = ResolveQuestCardInteractionState(card);
            var localPosition = ResolveQuestCardLocalPosition(card);
            localPosition = ApplyQuestCardInteractionLift(localPosition, card, interactionState, card == hoveredCard);
            var localRotation = ResolveQuestCardLocalRotation(card);
            var localScale = ResolveQuestCardLocalScale(card, interactionState, card == hoveredCard);
            if (!cardMoveTweens.TryGetValue(card, out var moveTween) || moveTween == null || !moveTween.IsActive())
                proxy.Transform.localPosition = localPosition;
            proxy.Transform.localRotation = localRotation;
            proxy.Transform.localScale = localScale;

            var knownFace = ShouldShowKnownFace(card);
            proxy.Front.SetActive(knownFace);
            proxy.Back.SetActive(!knownFace);

            if (knownFace)
                EnsureProxyFaceTexture(proxy, card.GetData().Id);

            UpdatePortraitProxy(proxy, card);
            UpdateInteractionHintProxy(proxy, card, interactionState);
            UpdateHandAccentProxy(proxy, card, interactionState);
            UpdateExtraActionButtonProxy(proxy, card);
            UpdatePowerLabel(proxy, card);
        }

        private void UpdateInteractionHintProxy(QuestCardProxy proxy, GameCard card, QuestCardInteractionState state)
        {
            if (proxy == null || card == null)
                return;

            var selectable = state == QuestCardInteractionState.SelectionTarget;
            var actionable = state == QuestCardInteractionState.Actionable;
            var hovered = card == hoveredCard;
            var source = selectionSourceCard == card && Time.unscaledTime <= selectionSourceValidUntil;
            SetInteractionObject(proxy.Highlight, hovered || source, source ? 0.34f : 0.18f, source ? 0.12f : 0.06f);
            SetActionMarkerObject(proxy.ActionHighlight, actionable, IsQuestVisibleExtraActionCard(card));
            SetTargetMarkerObject(proxy.TargetHighlight, selectable);

            if (proxy.InteractionLabelRoot == null || proxy.InteractionLabelText == null)
                return;

            var showLabel = selectable || actionable || source;
            if (proxy.InteractionLabelRoot.activeSelf != showLabel)
                proxy.InteractionLabelRoot.SetActive(showLabel);
            if (!showLabel)
                return;

            proxy.InteractionLabelText.text = selectable
                ? "\u9009\u62e9\u76ee\u6807"
                : source ? "\u64cd\u4f5c\u6765\u6e90" : GetQuestActionHintLabel(card);
            proxy.InteractionLabelText.color = selectable
                ? new Color(0.35f, 1f, 0.82f, 1f)
                : source ? new Color(0.56f, 0.90f, 1f, 1f) : new Color(1f, 0.82f, 0.28f, 1f);
            UpdateInteractionLabelPose(proxy);
        }

        private static string GetQuestActionHintLabel(GameCard card)
        {
            if (card == null || card.buttons == null || card.buttons.Count == 0)
                return "\u53ef\u64cd\u4f5c";

            var hasActivate = false;
            var hasSummon = false;
            var hasSpecialSummon = false;
            var hasBattle = false;
            var hasSet = false;
            var hasPosition = false;
            foreach (var button in card.buttons)
            {
                switch (button.type)
                {
                    case MDPro3.UI.ButtonType.Activate:
                        hasActivate = true;
                        break;
                    case MDPro3.UI.ButtonType.Summon:
                    case MDPro3.UI.ButtonType.PenSummon:
                        hasSummon = true;
                        break;
                    case MDPro3.UI.ButtonType.SpSummon:
                        hasSpecialSummon = true;
                        break;
                    case MDPro3.UI.ButtonType.Battle:
                        hasBattle = true;
                        break;
                    case MDPro3.UI.ButtonType.SetSpell:
                    case MDPro3.UI.ButtonType.SetMonster:
                    case MDPro3.UI.ButtonType.SetPendulum:
                        hasSet = true;
                        break;
                    case MDPro3.UI.ButtonType.ToAttackPosition:
                    case MDPro3.UI.ButtonType.ToDefensePosition:
                        hasPosition = true;
                        break;
                }
            }

            if (hasBattle)
                return "\u53ef\u653b\u51fb";
            if (hasActivate)
                return "\u53ef\u53d1\u52a8";
            if (hasSpecialSummon)
                return "\u53ef\u7279\u53ec";
            if (hasSummon)
                return "\u53ef\u53ec\u5524";
            if (hasSet)
                return "\u53ef\u653e\u7f6e";
            if (hasPosition)
                return "\u53ef\u8f6c\u5411";
            return "\u53ef\u64cd\u4f5c";
        }

        private void UpdateExtraActionButtonProxy(QuestCardProxy proxy, GameCard card)
        {
            if (proxy == null || card == null || card.p == null || proxy.ExtraActionButtonRoot == null)
                return;

            var button = GetPrimaryQuestExtraSummonButton(card);
            var show = IsQuestVisibleExtraActionCard(card) && button.HasValue;
            if (proxy.ExtraActionButtonRoot.activeSelf != show)
                proxy.ExtraActionButtonRoot.SetActive(show);
            if (!show)
            {
                if (proxy.ExtraActionButtonHit != null)
                {
                    proxy.ExtraActionButtonHit.Card = null;
                    proxy.ExtraActionButtonHit.ButtonType = 0;
                    proxy.ExtraActionButtonHit.Response = null;
                }
                return;
            }

            var info = button.Value;
            if (proxy.ExtraActionButtonHit != null)
            {
                proxy.ExtraActionButtonHit.Card = card;
                proxy.ExtraActionButtonHit.ButtonType = info.type;
                proxy.ExtraActionButtonHit.Response = info.response;
            }
            if (proxy.ExtraActionButtonText != null)
                proxy.ExtraActionButtonText.text = ResolveQuestExtraActionButtonLabel(info.type);

            var pulse = (Mathf.Sin(Time.unscaledTime * 5.2f + (card.md5 % 11) * 0.37f) + 1f) * 0.5f;
            proxy.ExtraActionButtonRoot.transform.localPosition = new Vector3(0f, CardThickness + 0.082f, -CardHeight * 0.18f);
            proxy.ExtraActionButtonRoot.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            proxy.ExtraActionButtonRoot.transform.localScale = Vector3.one * (ExtraActionButtonScale + pulse * 0.035f);
        }

        private static GameCard.DuelButtonInfo? GetPrimaryQuestExtraSummonButton(GameCard card)
        {
            if (card == null || card.buttons == null || card.buttons.Count == 0)
                return null;

            GameCard.DuelButtonInfo? fallback = null;
            foreach (var button in card.buttons)
            {
                if (!IsQuestSummonAction(button.type))
                    continue;
                if (button.type == MDPro3.UI.ButtonType.SpSummon)
                    return button;
                if (!fallback.HasValue)
                    fallback = button;
            }

            return fallback;
        }

        private static bool IsQuestSummonAction(MDPro3.UI.ButtonType type)
        {
            return type == MDPro3.UI.ButtonType.Summon
                || type == MDPro3.UI.ButtonType.SpSummon
                || type == MDPro3.UI.ButtonType.PenSummon;
        }

        private static string ResolveQuestExtraActionButtonLabel(MDPro3.UI.ButtonType type)
        {
            switch (type)
            {
                case MDPro3.UI.ButtonType.Summon:
                    return "\u53ec\u5524";
                case MDPro3.UI.ButtonType.PenSummon:
                    return "\u7075\u6446";
                default:
                    return "\u7279\u53ec";
            }
        }

        private void UpdateHandAccentProxy(QuestCardProxy proxy, GameCard card, QuestCardInteractionState state)
        {
            if (proxy == null || card == null || card.p == null)
                return;

            var isPlayerHand = card.p.controller == 0 && (card.p.location & (uint)CardLocation.Hand) > 0;
            SetHandAccentObject(
                proxy.HandAccent,
                isPlayerHand,
                state != QuestCardInteractionState.None || card == hoveredCard,
                ResolveQuestHandNormalizedEdge(card.p));
        }

        private static QuestCardInteractionState ResolveQuestCardInteractionState(GameCard card)
        {
            if (IsQuestFieldSelectionTarget(card))
                return QuestCardInteractionState.SelectionTarget;
            if (IsQuestActionableCard(card))
                return QuestCardInteractionState.Actionable;
            return QuestCardInteractionState.None;
        }

        private static Vector3 ApplyQuestCardInteractionLift(
            Vector3 localPosition,
            GameCard card,
            QuestCardInteractionState state,
            bool hovered)
        {
            var lift = 0f;
            var bob = 0f;
            var speed = 0f;
            switch (state)
            {
                case QuestCardInteractionState.SelectionTarget:
                    lift = SelectionTargetCardLift;
                    bob = SelectionTargetCardBob;
                    speed = 3.3f;
                    break;
                case QuestCardInteractionState.Actionable:
                    lift = ActionableCardLift;
                    bob = ActionableCardBob;
                    speed = 2.8f;
                    break;
            }

            if (hovered)
                lift += HoveredCardLift;

            if (lift <= 0f)
                return localPosition;

            var phase = Mathf.Abs(card == null ? 0 : card.md5 % 997) * 0.031f;
            var pulse = bob <= 0f ? 0f : (Mathf.Sin(Time.unscaledTime * speed + phase) + 1f) * 0.5f * bob;
            localPosition.y += lift + pulse;
            return localPosition;
        }

        private static void SetInteractionObject(GameObject target, bool active, float baseExpand, float pulseExpand)
        {
            if (target == null)
                return;

            if (target.activeSelf != active)
                target.SetActive(active);
            if (!active)
                return;

            var pulse = (Mathf.Sin(Time.unscaledTime * 5.5f) + 1f) * 0.5f;
            var expand = baseExpand + pulse * pulseExpand;
            target.transform.localPosition = new Vector3(0f, CardThickness + 0.020f, -CardHeight * 0.5f - 0.18f);
            target.transform.localScale = new Vector3(CardWidth * 0.84f + expand, 0.012f, 0.20f + pulse * 0.045f);
        }

        private static void SetActionMarkerObject(GameObject target, bool active, bool edgeOnly)
        {
            if (target == null)
                return;

            if (target.activeSelf != active)
                target.SetActive(active);
            if (!active)
                return;

            var pulse = (Mathf.Sin(Time.unscaledTime * 5.5f) + 1f) * 0.5f;
            if (edgeOnly)
            {
                target.transform.localPosition = new Vector3(0f, CardThickness + 0.003f, 0f);
                target.transform.localScale = new Vector3(
                    CardWidth + 0.55f + pulse * 0.18f,
                    0.010f,
                    CardHeight + 0.55f + pulse * 0.18f);
                return;
            }

            target.transform.localPosition = new Vector3(0f, CardThickness + 0.022f, ActionMarkerZ);
            target.transform.localScale = new Vector3(
                ActionMarkerBaseWidth + pulse * 0.18f,
                0.010f,
                ActionMarkerBaseDepth + pulse * 0.025f);
        }

        private static void SetTargetMarkerObject(GameObject target, bool active)
        {
            if (target == null)
                return;

            if (target.activeSelf != active)
                target.SetActive(active);
            if (!active)
                return;

            var pulse = (Mathf.Sin(Time.unscaledTime * 5.9f) + 1f) * 0.5f;
            target.transform.localPosition = new Vector3(0f, CardThickness + 0.034f, ActionMarkerZ + 0.10f);
            target.transform.localScale = new Vector3(
                CardWidth * 0.82f + pulse * 0.42f,
                0.020f,
                ActionMarkerBaseDepth * 0.88f + pulse * 0.07f);
        }

        private static void SetHandAccentObject(GameObject target, bool active, bool emphasized, float normalizedEdge)
        {
            if (target == null)
                return;

            if (target.activeSelf != active)
                target.SetActive(active);
            if (!active)
                return;

            var pulse = (Mathf.Sin(Time.unscaledTime * (emphasized ? 6.6f : 3.6f) + normalizedEdge * 2.4f) + 1f) * 0.5f;
            var emphasis = emphasized ? 1f : 0f;
            var width = HandAccentBaseWidth + pulse * (0.22f + emphasis * 0.35f);
            var depth = HandAccentBaseDepth + pulse * (0.035f + emphasis * 0.055f);
            target.transform.localPosition = new Vector3(0f, CardThickness + 0.018f, HandAccentZ);
            target.transform.localScale = new Vector3(width, 0.01f, depth);
        }

        private static bool IsQuestActionableCard(GameCard card)
        {
            if (card == null || card.p == null)
                return false;
            if (card.buttons == null || card.buttons.Count == 0)
                return false;
            if (IsQuestVisibleExtraActionCard(card))
                return true;
            if ((card.p.location & (uint)(CardLocation.Hand | CardLocation.Onfield | CardLocation.Grave | CardLocation.Removed)) == 0)
                return false;
            return true;
        }

        private void UpdatePowerLabel(QuestCardProxy proxy, GameCard card)
        {
            if (proxy == null
                || proxy.PowerLabelRoot == null
                || proxy.PowerLabelHeaderText == null
                || proxy.PowerLabelAttackText == null)
                return;

            if (!ShouldShowPowerLabel(card))
            {
                if (proxy.PowerLabelRoot.activeSelf)
                    proxy.PowerLabelRoot.SetActive(false);
                return;
            }

            var data = card.GetData();
            if (!proxy.PowerLabelRoot.activeSelf)
                proxy.PowerLabelRoot.SetActive(true);

            RefreshPowerLabelText(proxy, card, data);
            UpdatePowerLabelPose(proxy);
        }

        private void RefreshPowerLabelText(QuestCardProxy proxy, GameCard card, Card data)
        {
            if (proxy == null || data == null)
                return;

            var attackActive = card != null && card.p != null && ((card.p.position & (uint)CardPosition.Attack) > 0 || data.HasType(CardType.Link));
            var defenseActive = !data.HasType(CardType.Link) && !attackActive;
            var isLink = data.HasType(CardType.Link);

            proxy.PowerLabelHeaderText.text = FormatPowerHeader(card, data, attackActive);
            proxy.PowerLabelAttackText.fontSize = attackActive ? 24f : 22f;
            proxy.PowerLabelAttackText.text = FormatPowerValue("\u653b", data.GetAttackString(), ResolvePowerLabelColor(data.Attack, data.rAttack), attackActive);
            proxy.PowerLabelAttackText.transform.localPosition = isLink ? new Vector3(0f, -0.18f, 0.044f) : new Vector3(0f, 0.42f, 0.044f);
            proxy.PowerLabelAttackText.rectTransform.sizeDelta = new Vector2(PowerLabelBackplateWidth - 0.70f, 1.05f);

            if (proxy.PowerLabelDefenseText != null)
            {
                proxy.PowerLabelDefenseText.gameObject.SetActive(!isLink);
                proxy.PowerLabelDefenseText.fontSize = defenseActive ? 24f : 22f;
                proxy.PowerLabelDefenseText.transform.localPosition = new Vector3(0f, -1.38f, 0.044f);
                proxy.PowerLabelDefenseText.rectTransform.sizeDelta = new Vector2(PowerLabelBackplateWidth - 0.70f, 1.05f);
                proxy.PowerLabelDefenseText.text = isLink
                    ? string.Empty
                    : FormatPowerValue("\u5b88", data.GetDefenseString(), ResolvePowerLabelColor(data.Defense, data.rDefense), defenseActive);
            }
        }

        private void UpdatePowerLabelPose(QuestCardProxy proxy)
        {
            if (proxy == null || proxy.Transform == null || proxy.PowerLabelRoot == null)
                return;

            if (xrCamera == null)
            {
                proxy.PowerLabelRoot.transform.localPosition = new Vector3(0f, PowerLabelY, -PowerLabelCameraSideOffset);
                proxy.PowerLabelRoot.transform.localScale = Vector3.one * PowerLabelScale;
                FaceTextToCamera(proxy.PowerLabelRoot.transform);
                return;
            }

            var towardCamera = ResolvePlanarCameraDirectionLocal(proxy);
            if (HasVisiblePortrait(proxy))
            {
                var labelOffset = ResolvePortraitOverlayForwardOffset(proxy);
                proxy.PowerLabelRoot.transform.localPosition = new Vector3(
                    towardCamera.x * labelOffset,
                    ResolvePortraitTopLocalY(proxy) + PowerLabelPortraitTopGap + ResolvePowerLabelVerticalStagger(proxy.Card),
                    towardCamera.z * labelOffset);
                proxy.PowerLabelRoot.transform.localScale = Vector3.one * PowerLabelPortraitScale;
            }
            else
            {
                var labelOffset = ResolvePowerLabelCameraSideOffset(proxy);
                proxy.PowerLabelRoot.transform.localPosition = new Vector3(
                    towardCamera.x * labelOffset,
                    PowerLabelY,
                    towardCamera.z * labelOffset);
                proxy.PowerLabelRoot.transform.localScale = Vector3.one * PowerLabelScale;
            }

            FaceTextToCamera(proxy.PowerLabelRoot.transform);
        }

        private void UpdateInteractionLabelPose(QuestCardProxy proxy)
        {
            if (proxy == null || proxy.Transform == null || proxy.InteractionLabelRoot == null)
                return;

            if (HasVisiblePortrait(proxy))
            {
                var towardCamera = ResolvePlanarCameraDirectionLocal(proxy);
                var labelOffset = ResolvePortraitOverlayForwardOffset(proxy) + 0.22f;
                proxy.InteractionLabelRoot.transform.localPosition = new Vector3(
                    towardCamera.x * labelOffset,
                    ResolvePortraitTopLocalY(proxy) + InteractionLabelPortraitTopGap,
                    towardCamera.z * labelOffset);
                proxy.InteractionLabelRoot.transform.localScale = Vector3.one * InteractionLabelPortraitScale;
            }
            else
            {
                proxy.InteractionLabelRoot.transform.localPosition = new Vector3(0f, InteractionLabelY, InteractionLabelZ);
                proxy.InteractionLabelRoot.transform.localScale = Vector3.one * InteractionLabelScale;
            }

            FaceTextToCamera(proxy.InteractionLabelRoot.transform);
        }

        private Vector3 ResolvePlanarCameraDirectionLocal(QuestCardProxy proxy)
        {
            if (proxy == null || proxy.Transform == null || xrCamera == null)
                return new Vector3(0f, 0f, -1f);

            var cameraLocal = proxy.Transform.InverseTransformPoint(xrCamera.transform.position);
            var towardCamera = new Vector3(cameraLocal.x, 0f, cameraLocal.z);
            if (towardCamera.sqrMagnitude < 0.0001f)
                towardCamera = new Vector3(0f, 0f, -1f);
            return towardCamera.normalized;
        }

        private static bool HasVisiblePortrait(QuestCardProxy proxy)
        {
            return proxy != null
                && proxy.Portrait != null
                && proxy.Portrait.activeInHierarchy
                && proxy.PortraitRenderer != null
                && proxy.PortraitRenderer.enabled;
        }

        private static float ResolvePortraitTopLocalY(QuestCardProxy proxy)
        {
            if (proxy == null || proxy.Portrait == null)
                return PortraitBaseY + PortraitHeight;

            var portrait = proxy.Portrait.transform;
            return portrait.localPosition.y + Mathf.Abs(portrait.localScale.y) * 0.5f;
        }

        private static float ResolvePortraitOverlayForwardOffset(QuestCardProxy proxy)
        {
            if (proxy == null || proxy.Portrait == null)
                return PowerLabelPortraitForwardOffset;

            var width = Mathf.Abs(proxy.Portrait.transform.localScale.x);
            return Mathf.Clamp(width * 0.06f + PowerLabelPortraitForwardOffset, 0.95f, 2.4f);
        }

        private static float ResolvePowerLabelVerticalStagger(GameCard card)
        {
            if (card == null || card.p == null || (card.p.location & (uint)CardLocation.MonsterZone) == 0)
                return 0f;

            var sequence = Mathf.Clamp((int)card.p.sequence, 0, 6);
            var outerLift = Mathf.Abs(sequence - 2) * 0.10f;
            var alternatingLift = (sequence & 1) == 0 ? 0.32f : 0f;
            return outerLift + alternatingLift;
        }

        private static float ResolvePowerLabelCameraSideOffset(QuestCardProxy proxy)
        {
            if (proxy == null || proxy.Portrait == null || !proxy.Portrait.activeInHierarchy)
                return PowerLabelCameraSideOffset;

            var portraitWidth = Mathf.Abs(proxy.Portrait.transform.localScale.x);
            var avoidance = portraitWidth * PowerLabelPortraitAvoidanceFactor + PowerLabelPortraitAvoidancePadding;
            return PowerLabelCameraSideOffset + Mathf.Clamp(avoidance, 0f, 4.2f);
        }

        private static bool ShouldShowPowerLabel(GameCard card)
        {
            if (card == null || card.p == null || card.GetData() == null)
                return false;
            if (!card.GetData().HasType(CardType.Monster))
                return false;
            if ((card.p.location & (uint)CardLocation.MonsterZone) == 0)
                return false;
            if ((card.p.location & (uint)CardLocation.Overlay) > 0)
                return false;
            if ((card.p.position & (uint)CardPosition.FaceUp) == 0)
                return false;
            return true;
        }

        private static Color ResolvePowerLabelColor(int current, int original)
        {
            if (current < 0 || original < 0)
                return Color.white;
            if (current > original)
                return new Color(0.32f, 1f, 0.58f, 1f);
            if (current < original)
                return new Color(1f, 0.34f, 0.28f, 1f);
            return Color.white;
        }

        private static string FormatPowerHeader(GameCard card, Card data, bool attackActive)
        {
            if (data == null)
                return string.Empty;

            var extras = GetMonsterGradeLabel(data) + " " + GetMonsterGradeValue(data);
            if (data.HasType(CardType.Xyz))
            {
                var materialCount = 0;
                try
                {
                    materialCount = Program.instance?.ocgcore == null ? 0 : Program.instance.ocgcore.GCS_GetOverlays(card).Count;
                }
                catch
                {
                    materialCount = 0;
                }
                extras += " / \u7d20\u6750 " + materialCount;
            }
            if (data.HasType(CardType.Tuner))
                extras += " / \u8c03\u6574";

            return "<color=#" + ColorUtility.ToHtmlStringRGB(new Color(0.88f, 1f, 0.96f, 1f)) + ">"
                + extras
                + "</color>";
        }

        private static string GetMonsterGradeLabel(Card data)
        {
            if (data == null)
                return string.Empty;

            switch (data.GetLevelType())
            {
                case Card.LevelType.Rank:
                    return "\u9636\u7ea7";
                case Card.LevelType.Link:
                    return "LINK";
                default:
                    return "\u2605";
            }
        }

        private static string GetMonsterGradeValue(Card data)
        {
            if (data == null)
                return string.Empty;

            if (data.HasType(CardType.Link))
                return data.GetLinkCount().ToString();
            return Mathf.Max(0, data.Level).ToString();
        }

        private static string ColorizePowerLine(string label, string value, Color color, int size = 0)
        {
            var content = string.IsNullOrEmpty(label) ? value : label + " " + value;
            if (size > 0)
                content = "<size=" + size + ">" + content + "</size>";
            return "<color=#" + ColorUtility.ToHtmlStringRGB(color) + ">" + content + "</color>";
        }

        private static string FormatPowerValue(string label, string value, Color color, bool active)
        {
            var htmlColor = ColorUtility.ToHtmlStringRGB(color);
            return "<color=#8EDCFF>" + label + "</color> "
                + "<color=#" + htmlColor + ">" + value + "</color>";
        }

        private static bool IsQuestFieldSelectionTarget(GameCard card)
        {
            var core = Program.instance == null ? null : Program.instance.ocgcore;
            if (card == null || core == null || core.places == null)
                return false;

            foreach (var place in core.places)
                if (place != null && place.cardSelecting && place.cookieCard == card)
                    return true;

            return false;
        }

        private Vector3 ResolveQuestCardLocalPosition(GameCard card)
        {
            if (IsQuestVisibleExtraActionCard(card))
                return ResolveQuestExtraActionCardLocalPosition(card);

            var position = ScaleQuestBoardPosition(GameCard.GetCardPosition(card.p, card, card.overlayParent));
            if ((card.p.location & (uint)CardLocation.Hand) > 0)
            {
                return ResolveQuestHandLocalPosition(card.p);
            }

            if ((card.p.location & (uint)(CardLocation.Grave | CardLocation.Removed)) > 0)
            {
                position.y = TableCardY + Mathf.Clamp((int)card.p.sequence, 0, 8) * 0.035f;
                return position;
            }

            if ((card.p.location & (uint)CardLocation.Overlay) > 0)
            {
                var materialIndex = card.overlayParent == null
                    ? Mathf.Clamp(card.p.position, 0, 12)
                    : Mathf.Clamp(card.overlayParent.overFatherCount - 1 - card.p.position, 0, 12);
                position.y = TableCardY - 0.09f - materialIndex * 0.035f;
                return position;
            }

            position.y = TableCardY;
            return position;
        }

        private Vector3 ResolveQuestExtraActionCardLocalPosition(GameCard card)
        {
            var gps = new GPS
            {
                controller = 0,
                location = (uint)CardLocation.Extra,
                sequence = 0,
                position = (int)CardPosition.FaceUpAttack
            };
            var position = ScaleQuestBoardPosition(GameCard.GetCardPosition(gps));
            var index = ResolveQuestExtraActionCardIndex(card);
            var count = ResolveQuestExtraActionCardCount();
            var offset = index - (count - 1) * 0.5f;
            position.x += offset * ExtraActionCardSpacing;
            position.z += 7.4f;
            position.y = ExtraActionCardY + Mathf.Clamp(index, 0, 8) * 0.05f;
            return position;
        }

        private static Quaternion ResolveQuestCardLocalRotation(GameCard card)
        {
            if (IsQuestVisibleExtraActionCard(card))
                return Quaternion.identity;

            var euler = GameCard.GetCardRotation(card.p, card.GetData().Id);
            if ((card.p.location & (uint)CardLocation.Hand) > 0)
            {
                var offset = ResolveQuestHandSlotOffset(card.p);
                var normalizedEdge = ResolveQuestHandNormalizedEdge(card.p);
                var yaw = Mathf.Clamp(offset * HandCardFanYaw, -HandCardMaxFanYaw, HandCardMaxFanYaw);
                var roll = Mathf.Clamp(-offset * HandCardFanRoll, -9f, 9f);
                if (card.p.controller == 0)
                {
                    yaw = -yaw;
                }
                else
                {
                    roll = -roll;
                    euler.x += normalizedEdge * 0.8f;
                }

                euler.x -= normalizedEdge * 1.2f;
                euler.y += yaw;
                return Quaternion.Euler(euler.x, euler.y, roll);
            }
            return Quaternion.Euler(euler.x, euler.y, 0f);
        }

        private static Vector3 ResolveQuestCardLocalScale(GameCard card, QuestCardInteractionState state, bool hovered)
        {
            var scale = GameCard.GetCardScale(card.p);
            if (IsQuestVisibleExtraActionCard(card))
            {
                var extraScale = 1.06f;
                if (state != QuestCardInteractionState.None)
                    extraScale += 0.045f;
                if (hovered)
                    extraScale += 0.065f;
                return scale * extraScale;
            }

            if ((card.p.location & (uint)CardLocation.Hand) == 0)
                return scale;

            var normalizedEdge = ResolveQuestHandNormalizedEdge(card.p);
            var handScale = card.p.controller == 0
                ? Mathf.Lerp(HandCardCenterScale, HandCardEdgeScale, normalizedEdge * normalizedEdge)
                : Mathf.Lerp(0.94f, 0.88f, normalizedEdge);

            if (state != QuestCardInteractionState.None)
                handScale += 0.035f;
            if (hovered)
                handScale += HandCardHoverScale;

            return scale * handScale;
        }

        private static Vector3 ResolveQuestHandLocalPosition(GPS gps)
        {
            var offset = ResolveQuestHandSlotOffset(gps);
            var count = ResolveQuestHandCount(gps);
            var crowding = Mathf.InverseLerp(7f, 13f, count);
            var spacing = Mathf.Lerp(HandCardBaseSpacing, HandCardMinSpacing, crowding);
            var x = offset * spacing;
            if (gps.controller != 0)
                x = -x;

            var edge = Mathf.Abs(offset);
            var normalizedEdge = ResolveQuestHandNormalizedEdge(gps);
            var arc = normalizedEdge * normalizedEdge;
            var z = gps.controller == 0
                ? PlayerHandBaseZ + edge * HandCardFanDepth + arc * 0.62f
                : OpponentHandBaseZ - edge * HandCardFanDepth - arc * 0.52f;
            var phase = (float)gps.sequence * 0.47f + (gps.controller == 0 ? 0f : 1.3f);
            var floatWave = Mathf.Sin(Time.unscaledTime * (1.35f + normalizedEdge * 0.45f) + phase) * HandCardFloatAmplitude;
            var y = HandCardY + HandCardCenterLift * (1f - arc) - HandCardEdgeDrop * arc + floatWave;
            return new Vector3(x, y, z);
        }

        private static float ResolveQuestHandSlotOffset(GPS gps)
        {
            if (gps == null)
                return 0f;

            var count = ResolveQuestHandCount(gps);
            return (int)gps.sequence - (count - 1) * 0.5f;
        }

        private static float ResolveQuestHandNormalizedEdge(GPS gps)
        {
            if (gps == null)
                return 0f;

            var count = ResolveQuestHandCount(gps);
            var maxEdge = Mathf.Max((count - 1) * 0.5f, 1f);
            return Mathf.Clamp01(Mathf.Abs(ResolveQuestHandSlotOffset(gps)) / maxEdge);
        }

        private static int ResolveQuestHandCount(GPS gps)
        {
            if (gps == null)
                return 1;

            var fallback = Mathf.Max(1, (int)gps.sequence + 1);
            var core = Program.instance == null ? null : Program.instance.ocgcore;
            if (core == null)
                return fallback;

            try
            {
                var count = gps.controller == 0 ? core.GetMyHandCount() : core.GetOpHandCount();
                return Mathf.Max(fallback, count);
            }
            catch
            {
                return fallback;
            }
        }

        private static int ResolveQuestExtraActionCardIndex(GameCard card)
        {
            if (card == null)
                return 0;

            var index = 0;
            var core = Program.instance == null ? null : Program.instance.ocgcore;
            if (core == null || core.cards == null)
                return Mathf.Clamp((int)(card.p == null ? 0 : card.p.sequence), 0, 8);

            foreach (var candidate in core.cards)
            {
                if (!IsQuestVisibleExtraActionCard(candidate))
                    continue;
                if (candidate == card)
                    return index;
                index += 1;
            }

            return Mathf.Clamp((int)(card.p == null ? 0 : card.p.sequence), 0, 8);
        }

        private static int ResolveQuestExtraActionCardCount()
        {
            var count = 0;
            var core = Program.instance == null ? null : Program.instance.ocgcore;
            if (core == null || core.cards == null)
                return 1;

            foreach (var candidate in core.cards)
                if (IsQuestVisibleExtraActionCard(candidate))
                    count += 1;
            return Mathf.Max(1, count);
        }

        private static bool ShouldShowKnownFace(GameCard card)
        {
            if (card == null || card.p == null || card.GetData() == null || card.GetData().Id <= 0)
                return false;

            if (IsQuestVisibleExtraActionCard(card))
                return true;
            if ((card.p.position & (uint)CardPosition.FaceUp) > 0)
                return true;
            if (card.p.controller == 0 && (card.p.location & (uint)CardLocation.Hand) > 0)
                return true;
            if ((card.p.location & (uint)(CardLocation.Grave | CardLocation.Removed)) > 0)
                return true;

            return false;
        }

        private void EnsureProxyFaceTexture(QuestCardProxy proxy, int code)
        {
            if (proxy == null || code <= 0 || proxy.LoadedFaceCode == code || proxy.LoadingFaceCode == code)
                return;

            proxy.LoadingFaceCode = code;
            StartCoroutine(LoadProxyFaceTexture(proxy, code));
        }

        private IEnumerator LoadProxyFaceTexture(QuestCardProxy proxy, int code)
        {
            var task = TextureManager.LoadQuestFieldCardTextureAsync(code, true);
            while (!task.IsCompleted)
                yield return null;

            if (proxy == null || proxy.FrontRenderer == null || proxy.LoadingFaceCode != code)
                yield break;

            var texture = task.Result;
            if (texture != null)
            {
                var material = new Material(GetPlaceholderFaceMaterial()) { name = "QuestCardFace_" + code };
                ApplyTexture(material, texture);
                ReleaseProxyFaceMaterial(proxy);
                proxy.FrontRenderer.sharedMaterial = material;
                proxy.LoadedFaceCode = code;
            }

            proxy.LoadingFaceCode = 0;
        }

        private void UpdatePortraitProxy(QuestCardProxy proxy, GameCard card)
        {
            if (proxy == null || proxy.Portrait == null || card == null || card.p == null || card.GetData() == null)
                return;

            var showPortrait = ShouldShowPortrait(card);
            if (proxy.Portrait.activeSelf != showPortrait)
                proxy.Portrait.SetActive(showPortrait);
            if (!showPortrait)
                return;

            EnsurePortraitTexture(proxy, card.GetData().Id);
            FacePortraitToCamera(proxy.Portrait.transform);
        }

        private static bool ShouldShowPortrait(GameCard card)
        {
            if (card == null || card.p == null || card.GetData() == null)
                return false;
            if (!card.GetData().HasType(CardType.Monster))
                return false;
            if ((card.p.location & (uint)CardLocation.MonsterZone) == 0)
                return false;
            if ((card.p.location & (uint)CardLocation.Overlay) > 0)
                return false;
            if ((card.p.position & (uint)CardPosition.FaceUp) == 0)
                return false;
            return card.GetData().Id > 0;
        }

        private void EnsurePortraitTexture(QuestCardProxy proxy, int code)
        {
            if (proxy == null || code <= 0 || proxy.LoadedPortraitCode == code || proxy.LoadingPortraitCode == code)
                return;

            proxy.LoadingPortraitCode = code;
            StartCoroutine(LoadPortraitTexture(proxy, code));
        }

        private IEnumerator LoadPortraitTexture(QuestCardProxy proxy, int code)
        {
            var task = TextureManager.LoadUiPortraitAsync(code, true);
            while (!task.IsCompleted)
                yield return null;

            if (proxy == null || proxy.PortraitRenderer == null || proxy.LoadingPortraitCode != code)
                yield break;

            var texture = task.Result;
            if (texture != null)
            {
                var material = new Material(GetPortraitMaterial()) { name = "QuestMonsterPortrait_" + code };
                ApplyTexture(material, texture);
                ConfigureTransparentMaterial(material);
                material.renderQueue = (int)RenderQueue.Transparent + PortraitRenderQueueOffset;
                ReleaseProxyPortraitMaterial(proxy);
                proxy.PortraitRenderer.sharedMaterial = material;
                proxy.LoadedPortraitCode = code;

                var aspect = texture.height <= 0 ? 0.72f : (float)texture.width / texture.height;
                var width = Mathf.Clamp(PortraitHeight * aspect, 2.4f, PortraitMaxWidth);
                proxy.Portrait.transform.localScale = new Vector3(width, PortraitHeight, 1f);
                proxy.Portrait.transform.localPosition = ResolvePortraitLocalPosition();
            }

            proxy.LoadingPortraitCode = 0;
        }

        private void FacePortraitToCamera(Transform target)
        {
            if (target == null || xrCamera == null)
                return;

            var forward = target.position - xrCamera.transform.position;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f)
                return;

            target.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
        }

        private static Vector3 ResolvePortraitLocalPosition()
        {
            return new Vector3(0f, PortraitBaseY + PortraitHeight * 0.5f, 0f);
        }

        private void RemoveStaleCardProxies()
        {
            staleCards.Clear();
            foreach (var pair in cardProxies)
            {
                if (!visibleCards.Contains(pair.Key))
                    staleCards.Add(pair.Key);
            }

            foreach (var card in staleCards)
            {
                if (cardProxies.TryGetValue(card, out var proxy))
                    DestroyCardProxy(proxy);
                cardProxies.Remove(card);
            }
        }

        private void DestroyAllProxies()
        {
            foreach (var tween in cardMoveTweens.Values)
                if (tween != null && tween.IsActive())
                    tween.Kill(false);
            cardMoveTweens.Clear();

            foreach (var proxy in cardProxies.Values)
                DestroyCardProxy(proxy);
            cardProxies.Clear();

            foreach (var pile in pileProxies.Values)
                if (pile != null && pile.Root != null)
                    Destroy(pile.Root);
            pileProxies.Clear();
        }

        private void DestroyCardProxy(QuestCardProxy proxy)
        {
            if (proxy == null)
                return;

            if (proxy.Card != null && cardMoveTweens.TryGetValue(proxy.Card, out var moveTween))
            {
                if (moveTween != null && moveTween.IsActive())
                    moveTween.Kill(false);
                cardMoveTweens.Remove(proxy.Card);
            }

            ReleaseProxyFaceMaterial(proxy);
            ReleaseProxyPortraitMaterial(proxy);
            ReleaseProxyTextMaterial(proxy.PowerLabelHeaderTextMaterial);
            ReleaseProxyTextMaterial(proxy.PowerLabelAttackTextMaterial);
            ReleaseProxyTextMaterial(proxy.PowerLabelDefenseTextMaterial);
            ReleaseProxyTextMaterial(proxy.InteractionLabelTextMaterial);
            ReleaseProxyTextMaterial(proxy.ExtraActionButtonTextMaterial);
            proxy.LoadingFaceCode = 0;
            proxy.LoadingPortraitCode = 0;

            if (proxy.Root != null)
                Destroy(proxy.Root);
        }

        private void ReleaseProxyFaceMaterial(QuestCardProxy proxy)
        {
            if (proxy == null || proxy.FrontRenderer == null)
                return;

            if (proxy.LoadedFaceCode > 0)
                DestroyProxyInstanceMaterial(proxy.FrontRenderer.sharedMaterial);
            proxy.LoadedFaceCode = 0;
        }

        private void ReleaseProxyPortraitMaterial(QuestCardProxy proxy)
        {
            if (proxy == null || proxy.PortraitRenderer == null)
                return;

            if (proxy.LoadedPortraitCode > 0)
                DestroyProxyInstanceMaterial(proxy.PortraitRenderer.sharedMaterial);
            proxy.LoadedPortraitCode = 0;
        }

        private void ReleaseProxyTextMaterial(Material material)
        {
            DestroyProxyInstanceMaterial(material);
        }

        private static Material GetOwnedTextMaterial(TextMeshPro text)
        {
            if (text == null)
                return null;

            var material = text.fontMaterial;
            return material != null && material != text.fontSharedMaterial ? material : null;
        }

        private static void TrackOwnedTextMaterial(TextMeshPro text, List<Material> ownerMaterials, int renderQueue)
        {
            if (text == null)
                return;

            var material = text.fontMaterial;
            if (material == null)
                return;

            material.renderQueue = renderQueue;
            if (ownerMaterials == null || material == text.fontSharedMaterial || ownerMaterials.Contains(material))
                return;

            ownerMaterials.Add(material);
        }

        private void DestroyProxyInstanceMaterial(Material material)
        {
            if (material == null || IsSharedPresenterMaterial(material))
                return;

            Destroy(material);
        }

        private bool IsSharedPresenterMaterial(Material material)
        {
            return material == cardBackMaterial
                || material == cardSideMaterial
                || material == placeholderFaceMaterial
                || material == highlightMaterial
                || material == actionHighlightMaterial
                || material == targetHighlightMaterial
                || material == handAccentMaterial
                || material == powerLabelBackplateMaterial
                || material == pileFaceMaterial
                || material == portraitMaterial;
        }

        private void UpdatePileProxies(OcgCore core)
        {
            UpdatePileProxy(core, 0, CardLocation.Deck, "\u4e3b\u5361\u7ec4");
            UpdatePileProxy(core, 1, CardLocation.Deck, "\u4e3b\u5361\u7ec4");
            UpdatePileProxy(core, 0, CardLocation.Extra, "\u989d\u5916");
            UpdatePileProxy(core, 1, CardLocation.Extra, "\u989d\u5916");
        }

        private void UpdatePileProxy(OcgCore core, uint controller, CardLocation location, string label)
        {
            if (core == null)
                return;

            var count = core.GetLocationCardCount(location, controller);
            var key = controller + "_" + location;
            if (!pileProxies.TryGetValue(key, out var pile) || pile.Root == null)
            {
                pile = QuestPileProxy.Create(key, pileRoot, GetCardSideMaterial(), GetCardBackMaterial(), GetPileFaceMaterial());
                pileProxies[key] = pile;
            }

            pile.Root.SetActive(true);
            pile.SetVisibleCount(count);

            var gps = new GPS
            {
                controller = controller,
                location = (uint)location,
                sequence = 0,
                position = (int)CardPosition.FaceDownAttack
            };
            var position = ScaleQuestBoardPosition(GameCard.GetCardPosition(gps));
            position.y = PileCardY;
            var rotation = GameCard.GetCardRotation(gps);
            pile.Transform.localPosition = position;
            pile.Transform.localRotation = Quaternion.Euler(0f, rotation.y, 0f);
            pile.Label.text = (controller == 0 ? "\u6211\u65b9 " : "\u5bf9\u65b9 ") + label + "\n" + count + " \u5f20";
            pile.Hit.Controller = controller;
            pile.Hit.Location = location;
            FaceTextToCamera(pile.Label.transform);
        }

        private Vector3 ScaleQuestBoardPosition(Vector3 position)
        {
            if (visualProfile == QuestDuelVisualProfile.MdproReplica)
                return position;

            position.x *= QuestBoardScaleX;
            position.z *= QuestBoardScaleZ;
            return position;
        }

        private void FaceTextToCamera(Transform target)
        {
            if (target == null || xrCamera == null)
                return;

            var forward = target.position - xrCamera.transform.position;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f)
                return;

            target.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
        }

        private void SuppressLegacyDuelContainer(Transform legacyDuelContainer)
        {
            if (legacyDuelContainer == null)
            {
                cachedLegacyRenderers.Clear();
                cachedLegacyColliders.Clear();
                cachedLegacyCanvases.Clear();
                lastSuppressedLegacyDuelContainer = null;
                return;
            }

            var hiddenThisFrame = 0;
            var disabledThisFrame = 0;
            var now = Time.unscaledTime;
            if (legacyDuelContainer != lastSuppressedLegacyDuelContainer || now >= nextLegacySuppressionScanTime)
            {
                cachedLegacyRenderers.Clear();
                cachedLegacyColliders.Clear();
                cachedLegacyCanvases.Clear();
                lastSuppressedLegacyDuelContainer = legacyDuelContainer;
                nextLegacySuppressionScanTime = now + LegacySuppressionRescanInterval;

                foreach (var renderer in legacyDuelContainer.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer == null
                        || renderer.GetComponentInParent<QuestCardProxyHit>() != null
                        || IsRendererOwnedByQuestMate(renderer))
                        continue;

                    cachedLegacyRenderers.Add(renderer);
                    if (SuppressLegacyRenderer(renderer))
                    {
                        hiddenLegacyRendererCount += 1;
                        hiddenThisFrame += 1;
                    }
                }

                foreach (var collider in legacyDuelContainer.GetComponentsInChildren<Collider>(true))
                {
                    if (collider == null
                        || collider.GetComponentInParent<QuestCardProxyHit>() != null
                        || IsColliderOwnedByQuestMate(collider))
                        continue;

                    cachedLegacyColliders.Add(collider);
                    if (SuppressLegacyCollider(collider))
                    {
                        disabledLegacyColliderCount += 1;
                        disabledThisFrame += 1;
                    }
                }

                foreach (var canvas in legacyDuelContainer.GetComponentsInChildren<Canvas>(true))
                {
                    if (canvas == null)
                        continue;

                    cachedLegacyCanvases.Add(canvas);
                    canvas.enabled = false;
                }
            }
            else
            {
                for (var i = cachedLegacyRenderers.Count - 1; i >= 0; i--)
                {
                    var renderer = cachedLegacyRenderers[i];
                    if (renderer == null)
                    {
                        cachedLegacyRenderers.RemoveAt(i);
                        continue;
                    }

                    SuppressLegacyRenderer(renderer);
                }

                for (var i = cachedLegacyColliders.Count - 1; i >= 0; i--)
                {
                    var collider = cachedLegacyColliders[i];
                    if (collider == null)
                    {
                        cachedLegacyColliders.RemoveAt(i);
                        continue;
                    }

                    SuppressLegacyCollider(collider);
                }

                for (var i = cachedLegacyCanvases.Count - 1; i >= 0; i--)
                {
                    var canvas = cachedLegacyCanvases[i];
                    if (canvas == null)
                    {
                        cachedLegacyCanvases.RemoveAt(i);
                        continue;
                    }

                    canvas.enabled = false;
                }
            }

            if (!legacySuppressionLogged && (hiddenThisFrame > 0 || disabledThisFrame > 0))
            {
                legacySuppressionLogged = true;
                Debug.LogFormat(
                    "Quest native duel presenter isolated legacy MDPro duel container. RenderersOff={0}, CollidersDisabled={1}",
                    hiddenLegacyRendererCount,
                    disabledLegacyColliderCount);
            }
        }

        private bool IsRendererOwnedByQuestMate(Renderer renderer)
        {
            return renderer != null && IsTransformOwnedByAttachedQuestMate(renderer.transform);
        }

        private bool IsColliderOwnedByQuestMate(Collider collider)
        {
            return collider != null && IsTransformOwnedByAttachedQuestMate(collider.transform);
        }

        private bool IsTransformOwnedByAttachedQuestMate(Transform candidate)
        {
            if (candidate == null)
                return false;

            var core = Program.instance == null ? null : Program.instance.ocgcore;
            if (core == null)
                return false;

            for (var controller = 0; controller < 2; controller += 1)
            {
                var mate = core.GetQuestMate(controller);
                if (mate == null || mate.transform.parent == null)
                    continue;
                if (mate.transform.parent != nearMateAnchor && mate.transform.parent != farMateAnchor)
                    continue;
                if (candidate == mate.transform || candidate.IsChildOf(mate.transform))
                    return true;
            }

            return false;
        }

        private static bool SuppressLegacyRenderer(Renderer renderer)
        {
            if (renderer == null)
                return false;

            var changed = !renderer.forceRenderingOff;
            renderer.forceRenderingOff = true;
            return changed;
        }

        private static bool SuppressLegacyCollider(Collider collider)
        {
            if (collider == null)
                return false;

            var changed = collider.enabled;
            collider.enabled = false;
            return changed;
        }

        private static string GetTransformPath(Transform transform)
        {
            if (transform == null)
                return string.Empty;

            var names = new List<string>();
            var current = transform;
            while (current != null)
            {
                names.Add(current.name);
                current = current.parent;
            }

            names.Reverse();
            return string.Join("/", names);
        }

        private void LogDiagnostics(OcgCore core, Transform legacyDuelContainer)
        {
            if (!QuestVerboseProxyDiagnostics)
                return;

            if (Time.unscaledTime - lastDiagnosticsTime < ProxyDiagnosticsInterval)
                return;

            lastDiagnosticsTime = Time.unscaledTime;
            var legacyVisible = 0;
            if (legacyDuelContainer != null)
            {
                foreach (var renderer in legacyDuelContainer.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer != null && renderer.enabled && !renderer.forceRenderingOff && renderer.gameObject.activeInHierarchy)
                        legacyVisible += 1;
                }
            }

            var visiblePortraits = 0;
            var visiblePowerLabels = 0;
            foreach (var proxy in cardProxies.Values)
            {
                if (proxy == null)
                    continue;
                if (proxy.Portrait != null && proxy.Portrait.activeInHierarchy)
                    visiblePortraits += 1;
                if (proxy.PowerLabelRoot != null && proxy.PowerLabelRoot.activeInHierarchy)
                    visiblePowerLabels += 1;
            }

            Debug.LogFormat(
                "Quest native duel diagnostics. Cards={0}, Proxies={1}, Piles={2}, Portraits={3}, PowerLabels={4}, LegacyVisibleRenderers={5}, Message={6}, Popup={7}",
                core == null || core.cards == null ? 0 : core.cards.Count,
                cardProxies.Count,
                pileProxies.Count,
                visiblePortraits,
                visiblePowerLabels,
                legacyVisible,
                core == null ? "<none>" : core.currentMessage.ToString(),
                core != null && core.currentPopup != null);
        }

        private void CaptureDebugFrameIfUseful()
        {
            if (!QuestAutoDebugCapture)
                return;

            if (automaticDebugCaptureCount >= MaxAutomaticDebugCaptures)
                return;
            if (Time.unscaledTime < 5f)
                return;
            if (Time.unscaledTime - lastDebugCaptureTime < 7f)
                return;

            lastDebugCaptureTime = Time.unscaledTime;
            automaticDebugCaptureCount += 1;

            try
            {
                var directory = Path.Combine(Application.persistentDataPath, "QuestDebug");
                Directory.CreateDirectory(directory);
                var fileName = "quest-debug-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + automaticDebugCaptureCount + ".png";
                var relativePath = Path.Combine("QuestDebug", fileName).Replace('\\', '/');
                ScreenCapture.CaptureScreenshot(relativePath);
                Debug.Log("Quest debug screenshot requested: " + Path.Combine(directory, fileName));
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Quest debug screenshot request failed: " + ex.Message);
            }
        }

        private static bool TryCollectWorldBounds(GameObject root, out Bounds bounds)
        {
            bounds = default;
            if (root == null)
                return false;

            var initialized = false;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(false))
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                    continue;

                if (!initialized)
                {
                    bounds = renderer.bounds;
                    initialized = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            if (initialized)
                return true;

            foreach (var collider in root.GetComponentsInChildren<Collider>(false))
            {
                if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy)
                    continue;

                if (!initialized)
                {
                    bounds = collider.bounds;
                    initialized = true;
                }
                else
                {
                    bounds.Encapsulate(collider.bounds);
                }
            }

            return initialized;
        }

        private Material GetCardSideMaterial()
        {
            if (cardSideMaterial != null)
                return cardSideMaterial;

            var color = visualProfile == QuestDuelVisualProfile.MdproReplica
                ? new Color(0.028f, 0.035f, 0.052f, 1f)
                : new Color(0.035f, 0.038f, 0.043f, 1f);
            cardSideMaterial = CreateMaterial("QuestCardSideMaterial", color, false);
            return cardSideMaterial;
        }

        private Material GetCardBackMaterial()
        {
            if (cardBackMaterial != null)
                return cardBackMaterial;

            var color = visualProfile == QuestDuelVisualProfile.MdproReplica
                ? new Color(0.035f, 0.055f, 0.105f, 1f)
                : new Color(0.05f, 0.09f, 0.16f, 1f);
            cardBackMaterial = CreateMaterial("QuestCardBackMaterial", color, false);
            ApplyTexture(cardBackMaterial, LoadPreferredCardBackTexture() ?? CreateQuestFallbackCardBackTexture());
            return cardBackMaterial;
        }

        private Material GetPlaceholderFaceMaterial()
        {
            if (placeholderFaceMaterial != null)
                return placeholderFaceMaterial;

            var color = visualProfile == QuestDuelVisualProfile.MdproReplica
                ? new Color(0.075f, 0.095f, 0.145f, 1f)
                : new Color(0.18f, 0.16f, 0.11f, 1f);
            placeholderFaceMaterial = CreateMaterial("QuestCardFacePlaceholderMaterial", color, false);
            return placeholderFaceMaterial;
        }

        private Material GetPileFaceMaterial()
        {
            if (pileFaceMaterial != null)
                return pileFaceMaterial;

            var color = visualProfile == QuestDuelVisualProfile.MdproReplica
                ? new Color(0.055f, 0.16f, 0.34f, 1f)
                : new Color(0.02f, 0.26f, 0.30f, 1f);
            pileFaceMaterial = CreateMaterial("QuestPileFaceMaterial", color, false);
            return pileFaceMaterial;
        }

        private Material GetPortraitMaterial()
        {
            if (portraitMaterial != null)
                return portraitMaterial;

            portraitMaterial = CreateMaterial("QuestMonsterPortraitMaterial", Color.white, true);
            ConfigureTransparentMaterial(portraitMaterial);
            return portraitMaterial;
        }

        private Material GetHighlightMaterial()
        {
            if (highlightMaterial != null)
                return highlightMaterial;

            var color = visualProfile == QuestDuelVisualProfile.MdproReplica
                ? new Color(0.22f, 0.70f, 1f, 0.42f)
                : new Color(0.15f, 1f, 0.62f, 0.36f);
            highlightMaterial = CreateMaterial("QuestCardActionHighlightMaterial", color, true);
            return highlightMaterial;
        }

        private Material GetActionHighlightMaterial()
        {
            if (actionHighlightMaterial != null)
                return actionHighlightMaterial;

            var color = visualProfile == QuestDuelVisualProfile.MdproReplica
                ? new Color(0.30f, 0.78f, 1f, 0.50f)
                : new Color(1f, 0.72f, 0.12f, 0.46f);
            actionHighlightMaterial = CreateMaterial("QuestCardPlayableHighlightMaterial", color, true);
            return actionHighlightMaterial;
        }

        private Material GetTargetHighlightMaterial()
        {
            if (targetHighlightMaterial != null)
                return targetHighlightMaterial;

            targetHighlightMaterial = CreateMaterial("QuestCardTargetHighlightMaterial", new Color(0.10f, 0.96f, 0.82f, 0.62f), true);
            return targetHighlightMaterial;
        }

        private Material GetHandAccentMaterial()
        {
            if (handAccentMaterial != null)
                return handAccentMaterial;

            handAccentMaterial = CreateMaterial("QuestHandAccentMaterial", new Color(0.22f, 0.95f, 1f, 0.28f), true);
            return handAccentMaterial;
        }

        private Material GetPowerLabelBackplateMaterial()
        {
            if (powerLabelBackplateMaterial != null)
                return powerLabelBackplateMaterial;

            var color = visualProfile == QuestDuelVisualProfile.MdproReplica
                ? new Color(0.012f, 0.035f, 0.075f, 0.72f)
                : new Color(0.008f, 0.018f, 0.026f, 0.58f);
            powerLabelBackplateMaterial = CreateMaterial("QuestPowerLabelBackplateMaterial", color, true);
            powerLabelBackplateMaterial.renderQueue = (int)RenderQueue.Transparent + PowerLabelBackplateRenderQueueOffset;
            return powerLabelBackplateMaterial;
        }

        private void DestroyPresenterMaterials()
        {
            DestroyMaterial(ref cardBackMaterial);
            DestroyMaterial(ref cardSideMaterial);
            DestroyMaterial(ref placeholderFaceMaterial);
            DestroyMaterial(ref highlightMaterial);
            DestroyMaterial(ref actionHighlightMaterial);
            DestroyMaterial(ref targetHighlightMaterial);
            DestroyMaterial(ref handAccentMaterial);
            DestroyMaterial(ref powerLabelBackplateMaterial);
            DestroyMaterial(ref pileFaceMaterial);
            DestroyMaterial(ref portraitMaterial);
        }

        private void DestroyMaterial(ref Material material)
        {
            if (material != null)
                Destroy(material);
            material = null;
        }

        private static Material CreateMaterial(string name, Color color, bool transparent)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Unlit/Texture")
                ?? Shader.Find("Unlit/Color")
                ?? Shader.Find("Sprites/Default")
                ?? Shader.Find("Standard");
            var material = new Material(shader) { name = name };
            SetMaterialColor(material, color);
            if (material.HasProperty("_Cull"))
                material.SetFloat("_Cull", (float)CullMode.Off);

            if (transparent)
            {
                ConfigureTransparentMaterial(material);
            }
            else
            {
                if (material.HasProperty("_ZWrite"))
                    material.SetFloat("_ZWrite", 1f);
                material.renderQueue = (int)RenderQueue.Geometry;
            }

            return material;
        }

        private static Material CreateSummonMaterial(string name, Color color)
        {
            var material = CreateMaterial(name, color, true);
            material.renderQueue = (int)RenderQueue.Transparent + 20;
            if (material.HasProperty("_SrcBlend"))
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (material.HasProperty("_DstBlend"))
                material.SetFloat("_DstBlend", (float)BlendMode.One);
            if (material.HasProperty("_ZWrite"))
                material.SetFloat("_ZWrite", 0f);
            material.DisableKeyword("_ALPHABLEND_ON");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            return material;
        }

        private static void ConfigureTransparentMaterial(Material material)
        {
            if (material == null)
                return;

            material.renderQueue = (int)RenderQueue.Transparent;
            if (material.HasProperty("_Surface"))
                material.SetFloat("_Surface", 1f);
            if (material.HasProperty("_SrcBlend"))
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (material.HasProperty("_DstBlend"))
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty("_ZWrite"))
                material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.EnableKeyword("_ALPHABLEND_ON");
        }

        private static void SetMaterialColor(Material material, Color color)
        {
            if (material == null)
                return;

            material.color = color;
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
        }

        private static Mesh GetSharedQuadMesh()
        {
            if (sharedQuadMesh != null)
                return sharedQuadMesh;

            sharedQuadMesh = new Mesh { name = "QuestSharedQuadMesh" };
            sharedQuadMesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f)
            };
            sharedQuadMesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f)
            };
            sharedQuadMesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            sharedQuadMesh.RecalculateNormals();
            sharedQuadMesh.RecalculateBounds();
            return sharedQuadMesh;
        }

        private static void ApplyTexture(Material material, Texture texture)
        {
            if (material == null || texture == null)
                return;

            material.mainTexture = texture;
            if (material.HasProperty("_BaseMap"))
                material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_MainTex"))
                material.SetTexture("_MainTex", texture);
            SetMaterialColor(material, Color.white);
        }

        private static Texture2D LoadPreferredCardBackTexture()
        {
            if (preferredCardBackTexture != null)
                return preferredCardBackTexture;

            foreach (var path in GetPreferredCardBackPaths())
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                    continue;

                try
                {
                    var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                    {
                        name = "QuestYGOPro2CardBack",
                        filterMode = FilterMode.Trilinear,
                        wrapMode = TextureWrapMode.Clamp,
                        anisoLevel = 8
                    };
                    if (texture.LoadImage(File.ReadAllBytes(path), false))
                    {
                        preferredCardBackTexture = texture;
                        Debug.Log("Quest card back loaded from: " + path);
                        return preferredCardBackTexture;
                    }

                    Destroy(texture);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Quest card back load failed: " + path + " / " + ex.Message);
                }
            }

            return null;
        }

        private static IEnumerable<string> GetPreferredCardBackPaths()
        {
            yield return Path.Combine(Program.expansionsPath, PreferredCardBackRelativePath);
            yield return Path.Combine("Expansions", PreferredCardBackRelativePath);
        }

        private static Texture2D CreateQuestFallbackCardBackTexture()
        {
            if (fallbackCardBackTexture != null)
                return fallbackCardBackTexture;

            const int width = 512;
            const int height = 720;
            fallbackCardBackTexture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "QuestFallbackCardBack",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var border = Mathf.RoundToInt(width * 0.055f);
            for (var y = 0; y < height; y += 1)
            {
                var v = y / (float)(height - 1);
                for (var x = 0; x < width; x += 1)
                {
                    var u = x / (float)(width - 1);
                    var inner = x >= border && x < width - border && y >= border && y < height - border;
                    var ring = Mathf.Sin((u * 10.5f + v * 13.5f) * Mathf.PI) * 0.5f + 0.5f;
                    var glow = Mathf.Clamp01(1f - Mathf.Abs(u - 0.5f) * 1.8f) * Mathf.Clamp01(1f - Mathf.Abs(v - 0.5f) * 1.4f);
                    Color color;
                    if (!inner)
                    {
                        color = Color.Lerp(new Color(0.74f, 0.48f, 0.13f, 1f), new Color(1f, 0.84f, 0.35f, 1f), ring * 0.35f + glow * 0.25f);
                    }
                    else
                    {
                        var baseColor = Color.Lerp(new Color(0.025f, 0.08f, 0.20f, 1f), new Color(0.02f, 0.20f, 0.34f, 1f), v);
                        var line = Mathf.Pow(ring, 10f) * 0.18f;
                        color = Color.Lerp(baseColor, new Color(0.12f, 0.72f, 0.90f, 1f), line + glow * 0.20f);
                    }

                    fallbackCardBackTexture.SetPixel(x, y, color);
                }
            }

            fallbackCardBackTexture.Apply(false, true);
            return fallbackCardBackTexture;
        }

        private static void SetQuestOverlayLayer(GameObject target)
        {
            if (target == null)
                return;

            SetLayerRecursively(target, GetQuestOverlayLayer());
        }

        private static int GetQuestOverlayLayer()
        {
            var layer = LayerMask.NameToLayer("QuestOverlay");
            return layer >= 0 ? layer : FallbackQuestOverlayLayer;
        }

        private static void SetLayerRecursively(GameObject target, int layer)
        {
            if (target == null)
                return;

            target.layer = layer;
            foreach (Transform child in target.transform)
                SetLayerRecursively(child.gameObject, layer);
        }

        private sealed class SelectionGuideBadge
        {
            public readonly GameCard Target;
            public readonly Transform Root;
            public readonly LineRenderer Pointer;

            public SelectionGuideBadge(GameCard target, Transform root, LineRenderer pointer)
            {
                Target = target;
                Root = root;
                Pointer = pointer;
            }
        }

        private sealed class SelectionGuideRing
        {
            public readonly GameCard Target;
            public readonly LineRenderer Line;
            public readonly int TargetIndex;

            public SelectionGuideRing(GameCard target, LineRenderer line, int targetIndex)
            {
                Target = target;
                Line = line;
                TargetIndex = targetIndex;
            }
        }

        private sealed class SelectionGuideArc
        {
            public readonly GameCard Source;
            public readonly GameCard Target;
            public readonly LineRenderer Line;
            public readonly int TargetIndex;

            public SelectionGuideArc(GameCard source, GameCard target, LineRenderer line, int targetIndex)
            {
                Source = source;
                Target = target;
                Line = line;
                TargetIndex = targetIndex;
            }
        }

        private sealed class ChainGuideArc
        {
            public readonly GameCard Card;
            public readonly LineRenderer Line;
            public readonly uint Controller;
            public readonly int ChainIndex;
            public readonly int VisibleIndex;
            public readonly int VisibleCount;

            public ChainGuideArc(GameCard card, LineRenderer line, uint controller, int chainIndex, int visibleIndex, int visibleCount)
            {
                Card = card;
                Line = line;
                Controller = controller;
                ChainIndex = chainIndex;
                VisibleIndex = visibleIndex;
                VisibleCount = visibleCount;
            }
        }

        private sealed class ChainGuideBadge
        {
            public readonly GameCard Card;
            public readonly Transform Root;
            public readonly int VisibleIndex;
            public readonly float SourceRadius;

            public ChainGuideBadge(GameCard card, Transform root, int visibleIndex, float sourceRadius)
            {
                Card = card;
                Root = root;
                VisibleIndex = visibleIndex;
                SourceRadius = sourceRadius;
            }
        }

        private sealed class QuestCardProxy
        {
            public GameObject Root;
            public Transform Transform;
            public GameObject Front;
            public GameObject Back;
            public GameObject Highlight;
            public GameObject ActionHighlight;
            public GameObject TargetHighlight;
            public GameObject HandAccent;
            public GameObject Portrait;
            public GameObject PowerLabelRoot;
            public GameObject InteractionLabelRoot;
            public GameObject ExtraActionButtonRoot;
            public MeshRenderer FrontRenderer;
            public MeshRenderer PortraitRenderer;
            public TextMeshPro PowerLabelHeaderText;
            public TextMeshPro PowerLabelAttackText;
            public TextMeshPro PowerLabelDefenseText;
            public TextMeshPro InteractionLabelText;
            public TextMeshPro ExtraActionButtonText;
            public Material PowerLabelHeaderTextMaterial;
            public Material PowerLabelAttackTextMaterial;
            public Material PowerLabelDefenseTextMaterial;
            public Material InteractionLabelTextMaterial;
            public Material ExtraActionButtonTextMaterial;
            public QuestExtraActionButtonHit ExtraActionButtonHit;
            public QuestCardProxyHit Hit;
            public GameCard Card;
            public int LoadedFaceCode;
            public int LoadingFaceCode;
            public int LoadedPortraitCode;
            public int LoadingPortraitCode;

            public static QuestCardProxy Create(
                GameCard card,
                Transform parent,
                Material sideMaterial,
                Material backMaterial,
                Material faceMaterial,
                Material highlightMaterial,
                Material actionHighlightMaterial,
                Material targetHighlightMaterial,
                Material handAccentMaterial,
                Material powerLabelBackplateMaterial)
            {
                var root = new GameObject("QuestCardProxy_" + (card == null ? "null" : card.md5.ToString()));
                SetQuestOverlayLayer(root);
                root.transform.SetParent(parent, false);
                var hit = root.AddComponent<QuestCardProxyHit>();
                hit.Card = card;
                root.AddComponent<GameCardMono>().cookieCard = card;
                var collider = root.AddComponent<BoxCollider>();
                collider.size = new Vector3(CardWidth, CardThickness * 2.5f, CardHeight);
                collider.center = new Vector3(0f, CardThickness * 0.5f, 0f);

                var side = GameObject.CreatePrimitive(PrimitiveType.Cube);
                side.name = "QuestCardProxySide";
                SetQuestOverlayLayer(side);
                UnityEngine.Object.Destroy(side.GetComponent<Collider>());
                side.transform.SetParent(root.transform, false);
                side.transform.localPosition = new Vector3(0f, CardThickness * 0.5f, 0f);
                side.transform.localScale = new Vector3(CardWidth, CardThickness, CardHeight);
                ConfigureRenderer(side.GetComponent<MeshRenderer>(), sideMaterial);

                var front = CreateCardQuad("QuestCardProxyFront", root.transform, CardThickness + 0.006f, faceMaterial);
                var back = CreateCardQuad("QuestCardProxyBack", root.transform, CardThickness + 0.012f, backMaterial);
                var portrait = CreatePortraitQuad("QuestCardProxyPortrait", root.transform, faceMaterial);
                var powerLabel = CreatePowerLabel(root.transform, powerLabelBackplateMaterial, handAccentMaterial);
                var interactionLabel = CreateInteractionLabel(root.transform);
                var extraActionButton = CreateExtraActionButton(root.transform, handAccentMaterial);
                var powerLabelHeaderText = FindTextByName(powerLabel, "QuestCardProxyPowerHeaderText");
                var powerLabelAttackText = FindTextByName(powerLabel, "QuestCardProxyPowerAttackText");
                var powerLabelDefenseText = FindTextByName(powerLabel, "QuestCardProxyPowerDefenseText");
                var interactionLabelText = interactionLabel.GetComponentInChildren<TextMeshPro>(true);
                var extraActionButtonText = extraActionButton.GetComponentInChildren<TextMeshPro>(true);
                var extraActionButtonHit = extraActionButton.GetComponent<QuestExtraActionButtonHit>();
                var highlight = CreateHighlightCube("QuestCardProxySelectionHighlight", root.transform, CardThickness + 0.018f, highlightMaterial);
                var actionHighlight = CreateHighlightCube("QuestCardProxyPlayableHighlight", root.transform, CardThickness + 0.020f, actionHighlightMaterial);
                var targetHighlight = CreateHighlightCube("QuestCardProxyTargetHighlight", root.transform, CardThickness + 0.024f, targetHighlightMaterial);
                var handAccent = CreateHighlightCube("QuestCardProxyHandAccent", root.transform, CardThickness + 0.018f, handAccentMaterial);

                return new QuestCardProxy
                {
                    Root = root,
                    Transform = root.transform,
                    Front = front,
                    Back = back,
                    Highlight = highlight,
                    ActionHighlight = actionHighlight,
                    TargetHighlight = targetHighlight,
                    HandAccent = handAccent,
                    Portrait = portrait,
                    PowerLabelRoot = powerLabel,
                    InteractionLabelRoot = interactionLabel,
                    ExtraActionButtonRoot = extraActionButton,
                    FrontRenderer = front.GetComponent<MeshRenderer>(),
                    PortraitRenderer = portrait.GetComponent<MeshRenderer>(),
                    PowerLabelHeaderText = powerLabelHeaderText,
                    PowerLabelAttackText = powerLabelAttackText,
                    PowerLabelDefenseText = powerLabelDefenseText,
                    InteractionLabelText = interactionLabelText,
                    ExtraActionButtonText = extraActionButtonText,
                    PowerLabelHeaderTextMaterial = GetOwnedTextMaterial(powerLabelHeaderText),
                    PowerLabelAttackTextMaterial = GetOwnedTextMaterial(powerLabelAttackText),
                    PowerLabelDefenseTextMaterial = GetOwnedTextMaterial(powerLabelDefenseText),
                    InteractionLabelTextMaterial = GetOwnedTextMaterial(interactionLabelText),
                    ExtraActionButtonTextMaterial = GetOwnedTextMaterial(extraActionButtonText),
                    ExtraActionButtonHit = extraActionButtonHit,
                    Hit = hit,
                    Card = card
                };
            }

            private static TextMeshPro FindTextByName(GameObject root, string name)
            {
                if (root == null)
                    return null;

                var texts = root.GetComponentsInChildren<TextMeshPro>(true);
                foreach (var text in texts)
                    if (text != null && text.name == name)
                        return text;
                return null;
            }

            private static GameObject CreateHighlightCube(string name, Transform parent, float y, Material material)
            {
                var highlight = GameObject.CreatePrimitive(PrimitiveType.Cube);
                highlight.name = name;
                SetQuestOverlayLayer(highlight);
                UnityEngine.Object.Destroy(highlight.GetComponent<Collider>());
                highlight.transform.SetParent(parent, false);
                highlight.transform.localPosition = new Vector3(0f, y, 0f);
                highlight.transform.localScale = new Vector3(CardWidth + 0.26f, 0.012f, CardHeight + 0.26f);
                ConfigureRenderer(highlight.GetComponent<MeshRenderer>(), material);
                highlight.SetActive(false);
                return highlight;
            }

            private static GameObject CreateCardQuad(string name, Transform parent, float y, Material material)
            {
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = name;
                SetQuestOverlayLayer(quad);
                UnityEngine.Object.Destroy(quad.GetComponent<Collider>());
                quad.transform.SetParent(parent, false);
                quad.transform.localPosition = new Vector3(0f, y, 0f);
                quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                quad.transform.localScale = new Vector3(CardWidth, CardHeight, 1f);
                ConfigureRenderer(quad.GetComponent<MeshRenderer>(), material);
                return quad;
            }

            private static GameObject CreatePortraitQuad(string name, Transform parent, Material material)
            {
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = name;
                SetQuestOverlayLayer(quad);
                UnityEngine.Object.Destroy(quad.GetComponent<Collider>());
                quad.transform.SetParent(parent, false);
                quad.transform.localPosition = ResolvePortraitLocalPosition();
                quad.transform.localRotation = Quaternion.identity;
                quad.transform.localScale = new Vector3(PortraitHeight * 0.72f, PortraitHeight, 1f);
                ConfigureRenderer(quad.GetComponent<MeshRenderer>(), material);
                quad.SetActive(false);
                return quad;
            }

            private static GameObject CreatePowerLabel(Transform parent, Material backplateMaterial, Material accentMaterial)
            {
                var labelRoot = new GameObject("QuestCardProxyPowerLabel");
                SetQuestOverlayLayer(labelRoot);
                labelRoot.transform.SetParent(parent, false);
                labelRoot.transform.localPosition = new Vector3(0f, PowerLabelY, -PowerLabelCameraSideOffset);
                labelRoot.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                labelRoot.transform.localScale = Vector3.one * PowerLabelScale;

                var backplate = GameObject.CreatePrimitive(PrimitiveType.Quad);
                backplate.name = "QuestCardProxyPowerBackplate";
                SetQuestOverlayLayer(backplate);
                UnityEngine.Object.Destroy(backplate.GetComponent<Collider>());
                backplate.transform.SetParent(labelRoot.transform, false);
                backplate.transform.localPosition = new Vector3(0f, -0.05f, 0.018f);
                backplate.transform.localRotation = Quaternion.identity;
                backplate.transform.localScale = new Vector3(PowerLabelBackplateWidth, PowerLabelBackplateHeight, 1f);
                ConfigureRenderer(backplate.GetComponent<MeshRenderer>(), backplateMaterial);
                var backplateRenderer = backplate.GetComponent<MeshRenderer>();
                if (backplateRenderer != null)
                    backplateRenderer.sortingOrder = 112;

                CreatePowerLabelAccent(labelRoot.transform, accentMaterial, new Vector3(0f, PowerLabelBackplateHeight * 0.47f, 0.030f), new Vector3(PowerLabelBackplateWidth * 0.92f, 0.045f, 1f), 114);
                CreatePowerLabelAccent(labelRoot.transform, accentMaterial, new Vector3(0f, -PowerLabelBackplateHeight * 0.47f, 0.030f), new Vector3(PowerLabelBackplateWidth * 0.62f, 0.032f, 1f), 114);

                CreatePowerText(
                    labelRoot.transform,
                    "QuestCardProxyPowerHeaderText",
                    new Vector2(0f, 1.72f),
                    new Vector2(PowerLabelBackplateWidth - 0.55f, 1.10f),
                    15f,
                    TextAlignmentOptions.Center,
                    120);
                CreatePowerText(
                    labelRoot.transform,
                    "QuestCardProxyPowerAttackText",
                    new Vector2(0f, 0.42f),
                    new Vector2(PowerLabelBackplateWidth - 0.70f, 1.05f),
                    22f,
                    TextAlignmentOptions.Center,
                    121);
                CreatePowerText(
                    labelRoot.transform,
                    "QuestCardProxyPowerDefenseText",
                    new Vector2(0f, -1.38f),
                    new Vector2(PowerLabelBackplateWidth - 0.70f, 1.05f),
                    22f,
                    TextAlignmentOptions.Center,
                    121);

                labelRoot.SetActive(false);
                return labelRoot;
            }

            private static GameObject CreateExtraActionButton(Transform parent, Material accentMaterial)
            {
                var buttonRoot = new GameObject("QuestExtraActionButton");
                SetQuestOverlayLayer(buttonRoot);
                buttonRoot.transform.SetParent(parent, false);
                buttonRoot.transform.localPosition = new Vector3(0f, CardThickness + 0.082f, -CardHeight * 0.18f);
                buttonRoot.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                buttonRoot.transform.localScale = Vector3.one * ExtraActionButtonScale;

                var hit = buttonRoot.AddComponent<QuestExtraActionButtonHit>();
                var collider = buttonRoot.AddComponent<BoxCollider>();
                collider.size = new Vector3(ExtraActionButtonWidth, ExtraActionButtonHeight, 0.20f);
                collider.center = Vector3.zero;

                var backplate = GameObject.CreatePrimitive(PrimitiveType.Quad);
                backplate.name = "QuestExtraActionButtonBackplate";
                SetQuestOverlayLayer(backplate);
                UnityEngine.Object.Destroy(backplate.GetComponent<Collider>());
                backplate.transform.SetParent(buttonRoot.transform, false);
                backplate.transform.localPosition = new Vector3(0f, 0f, 0.025f);
                backplate.transform.localRotation = Quaternion.identity;
                backplate.transform.localScale = new Vector3(ExtraActionButtonWidth, ExtraActionButtonHeight, 1f);
                ConfigureRenderer(backplate.GetComponent<MeshRenderer>(), accentMaterial);
                var renderer = backplate.GetComponent<MeshRenderer>();
                if (renderer != null)
                    renderer.sortingOrder = 132;

                var textObject = new GameObject("QuestExtraActionButtonText");
                SetQuestOverlayLayer(textObject);
                textObject.transform.SetParent(buttonRoot.transform, false);
                textObject.transform.localPosition = new Vector3(0f, 0f, 0.052f);
                textObject.transform.localRotation = Quaternion.identity;
                textObject.transform.localScale = Vector3.one;

                var text = textObject.AddComponent<TextMeshPro>();
                text.alignment = TextAlignmentOptions.Center;
                text.fontSize = 1.55f;
                text.fontStyle = FontStyles.Bold;
                text.richText = false;
                text.enableWordWrapping = false;
                text.overflowMode = TextOverflowModes.Overflow;
                text.text = "\u7279\u53ec";
                text.color = Color.white;
                text.outlineWidth = 0.24f;
                text.outlineColor = new Color(0f, 0f, 0f, 0.92f);
                text.rectTransform.sizeDelta = new Vector2(ExtraActionButtonWidth, ExtraActionButtonHeight);
                ConfigureTextOverlay(text, 134);

                buttonRoot.SetActive(false);
                return buttonRoot;
            }

            private static TextMeshPro CreatePowerText(
                Transform parent,
                string name,
                Vector2 anchoredPosition,
                Vector2 size,
                float fontSize,
                TextAlignmentOptions alignment,
                int sortingOrder)
            {
                var textObject = new GameObject(name);
                SetQuestOverlayLayer(textObject);
                textObject.transform.SetParent(parent, false);
                textObject.transform.localPosition = new Vector3(anchoredPosition.x, anchoredPosition.y, 0.044f);
                textObject.transform.localRotation = Quaternion.identity;
                textObject.transform.localScale = Vector3.one;

                var text = textObject.AddComponent<TextMeshPro>();
                text.alignment = alignment;
                text.fontSize = fontSize;
                text.fontStyle = FontStyles.Bold;
                text.richText = true;
                text.enableWordWrapping = false;
                text.overflowMode = TextOverflowModes.Overflow;
                text.lineSpacing = 0f;
                text.text = string.Empty;
                text.color = Color.white;
                text.outlineWidth = 0.28f;
                text.outlineColor = new Color(0f, 0f, 0f, 0.90f);
                text.margin = new Vector4(0.08f, 0.06f, 0.08f, 0.06f);
                text.rectTransform.sizeDelta = size;
                ConfigureTextOverlay(text, sortingOrder);
                return text;
            }

            private static GameObject CreatePowerLabelAccent(Transform parent, Material material, Vector3 localPosition, Vector3 localScale, int sortingOrder)
            {
                var accent = GameObject.CreatePrimitive(PrimitiveType.Quad);
                accent.name = "QuestCardProxyPowerAccent";
                SetQuestOverlayLayer(accent);
                UnityEngine.Object.Destroy(accent.GetComponent<Collider>());
                accent.transform.SetParent(parent, false);
                accent.transform.localPosition = localPosition;
                accent.transform.localRotation = Quaternion.identity;
                accent.transform.localScale = localScale;
                ConfigureRenderer(accent.GetComponent<MeshRenderer>(), material);
                var renderer = accent.GetComponent<MeshRenderer>();
                if (renderer != null)
                    renderer.sortingOrder = sortingOrder;
                return accent;
            }

            private static GameObject CreateInteractionLabel(Transform parent)
            {
                var labelRoot = new GameObject("QuestCardProxyInteractionLabel");
                SetQuestOverlayLayer(labelRoot);
                labelRoot.transform.SetParent(parent, false);
                labelRoot.transform.localPosition = new Vector3(0f, InteractionLabelY, InteractionLabelZ);
                labelRoot.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                labelRoot.transform.localScale = Vector3.one * InteractionLabelScale;

                var textObject = new GameObject("QuestCardProxyInteractionText");
                SetQuestOverlayLayer(textObject);
                textObject.transform.SetParent(labelRoot.transform, false);
                textObject.transform.localPosition = Vector3.zero;
                textObject.transform.localRotation = Quaternion.identity;
                textObject.transform.localScale = Vector3.one;

                var text = textObject.AddComponent<TextMeshPro>();
                text.alignment = TextAlignmentOptions.Center;
                text.fontSize = 17.5f;
                text.fontStyle = FontStyles.Bold;
                text.richText = true;
                text.enableWordWrapping = false;
                text.text = string.Empty;
                text.color = Color.white;
                text.outlineWidth = 0.30f;
                text.outlineColor = new Color(0f, 0f, 0f, 0.95f);
                text.margin = new Vector4(0.5f, 0.15f, 0.5f, 0.15f);
                ConfigureTextOverlay(text, 110);

                labelRoot.SetActive(false);
                return labelRoot;
            }

            private static void ConfigureTextOverlay(TextMeshPro text, int sortingOrder)
            {
                if (text == null)
                    return;

                var renderer = text.GetComponent<Renderer>();
                if (renderer != null)
                {
                    renderer.sortingOrder = sortingOrder;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }

                var material = text.fontMaterial;
                if (material != null)
                    material.renderQueue = (int)RenderQueue.Transparent + TextOverlayRenderQueueOffset;
            }

            public static void ConfigureRenderer(Renderer renderer, Material material)
            {
                if (renderer == null)
                    return;

                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        private sealed class PresentationTransient
        {
            public readonly GameObject Root;
            public readonly Material Material;

            public PresentationTransient(GameObject root, Material material)
            {
                Root = root;
                Material = material;
            }
        }

        private sealed class QuestPileProxy
        {
            public GameObject Root;
            public Transform Transform;
            public TextMeshPro Label;
            public QuestPileProxyHit Hit;
            private List<GameObject> layers = new List<GameObject>();

            public static QuestPileProxy Create(
                string key,
                Transform parent,
                Material sideMaterial,
                Material backMaterial,
                Material faceMaterial)
            {
                var root = new GameObject("QuestPileProxy_" + key);
                SetQuestOverlayLayer(root);
                root.transform.SetParent(parent, false);
                var hit = root.AddComponent<QuestPileProxyHit>();
                var collider = root.AddComponent<BoxCollider>();
                collider.size = new Vector3(CardWidth, 0.75f, CardHeight);
                collider.center = new Vector3(0f, 0.35f, 0f);

                var pileLayers = new List<GameObject>();
                for (var index = 0; index < 5; index += 1)
                    pileLayers.Add(CreatePileLayer(root.transform, index, sideMaterial, backMaterial));

                var labelObject = new GameObject("QuestPileProxyLabel");
                SetQuestOverlayLayer(labelObject);
                labelObject.transform.SetParent(root.transform, false);
                labelObject.transform.localPosition = new Vector3(0f, 0.92f, 0f);
                labelObject.transform.localScale = Vector3.one * 0.84f;
                var label = labelObject.AddComponent<TextMeshPro>();
                label.alignment = TextAlignmentOptions.Center;
                label.fontSize = 2.6f;
                label.fontStyle = FontStyles.Bold;
                label.color = new Color(0.88f, 1f, 1f, 1f);
                label.outlineWidth = 0.18f;
                label.outlineColor = new Color(0f, 0f, 0f, 0.95f);
                label.enableWordWrapping = false;
                label.text = string.Empty;

                return new QuestPileProxy
                {
                    Root = root,
                    Transform = root.transform,
                    Label = label,
                    Hit = hit,
                    layers = pileLayers
                };
            }

            public void SetVisibleCount(int count)
            {
                var visibleLayers = Mathf.Clamp(count, 0, layers.Count);
                for (var index = 0; index < layers.Count; index += 1)
                    if (layers[index] != null && layers[index].activeSelf != index < visibleLayers)
                        layers[index].SetActive(index < visibleLayers);
            }

            private static GameObject CreatePileLayer(Transform parent, int index, Material sideMaterial, Material backMaterial)
            {
                var layer = new GameObject("QuestPileLayer_" + index);
                SetQuestOverlayLayer(layer);
                layer.transform.SetParent(parent, false);
                layer.transform.localPosition = new Vector3(0f, index * 0.035f, 0f);

                var side = GameObject.CreatePrimitive(PrimitiveType.Cube);
                side.name = "QuestPileSide";
                SetQuestOverlayLayer(side);
                UnityEngine.Object.Destroy(side.GetComponent<Collider>());
                side.transform.SetParent(layer.transform, false);
                side.transform.localPosition = new Vector3(0f, CardThickness * 0.5f, 0f);
                side.transform.localScale = new Vector3(CardWidth, CardThickness, CardHeight);
                QuestCardProxy.ConfigureRenderer(side.GetComponent<MeshRenderer>(), sideMaterial);

                var back = GameObject.CreatePrimitive(PrimitiveType.Quad);
                back.name = "QuestPileBack";
                SetQuestOverlayLayer(back);
                UnityEngine.Object.Destroy(back.GetComponent<Collider>());
                back.transform.SetParent(layer.transform, false);
                back.transform.localPosition = new Vector3(0f, CardThickness + 0.006f, 0f);
                back.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                back.transform.localScale = new Vector3(CardWidth, CardHeight, 1f);
                QuestCardProxy.ConfigureRenderer(back.GetComponent<MeshRenderer>(), backMaterial);
                return layer;
            }
        }
    }

    public sealed class QuestCardProxyHit : MonoBehaviour
    {
        public GameCard Card;
    }

    public sealed class QuestExtraActionButtonHit : MonoBehaviour
    {
        public GameCard Card;
        public List<int> Response;
        public MDPro3.UI.ButtonType ButtonType;
    }

    public sealed class QuestPileProxyHit : MonoBehaviour
    {
        public uint Controller;
        public CardLocation Location;
    }
}
