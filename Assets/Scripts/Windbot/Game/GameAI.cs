using System.Linq;
using System;
using System.Collections.Generic;
using System.Threading;
using WindBot.Game.AI;
using YGOSharp.OCGWrapper.Enums;

namespace WindBot.Game
{
    public class GameAI
    {
        public GameClient Game { get; private set; }
        public Duel Duel { get; private set; }
        public Executor Executor { get; set; }

        private Dialogs _dialogs;
        private A35DecisionProvider _a35;

        // record activated count to prevent infinite actions
        private Dictionary<int, int> _activatedCards;

        public GameAI(GameClient game, Duel duel)
        {
            Game = game;
            Duel = duel;

            _dialogs = new Dialogs(game);
            _activatedCards = new Dictionary<int, int>();
            _a35 = A35DecisionProvider.FromConfig(duel);
            if (_a35 != null)
                Logger.WriteLine("[A35] action-advantage decision provider enabled.");
        }

        private void CheckSurrender()
        {
            foreach (CardExecutor exec in Executor.Executors)
            {
                if (exec.Type == ExecutorType.Surrender && exec.Func())
                {
                    _dialogs.SendSurrender();
                    Game.Surrender();
                }
            }
        }

        /// <summary>
        /// Called when the AI got the error message.
        /// </summary>
        public void OnRetry()
        {
            _dialogs.SendSorry();
        }

        public void OnDeckError(string card)
        {
            _dialogs.SendDeckSorry(card);
            Thread.Sleep(1000);
            _dialogs.SendSurrender();
            Game.Connection.Close();
        }

        /// <summary>
        /// Called when the AI join the game.
        /// </summary>
        public void OnJoinGame()
        {
            _dialogs.SendWelcome();
        }

        /// <summary>
        /// Called when the duel starts.
        /// </summary>
        public void OnStart()
        {
            _dialogs.SendDuelStart();
        }

        /// <summary>
        /// Customized called when the AI do something in a duel.
        /// </summary>
        public void SendCustomChat(int index, params object[] opts)
        {
            _dialogs.SendCustomChat(index, opts);
        }

        /// <summary>
        /// Called when the AI do the rock-paper-scissors.
        /// </summary>
        /// <returns>1 for Scissors, 2 for Rock, 3 for Paper.</returns>
        public int OnRockPaperScissors()
        {
            return Executor.OnRockPaperScissors();
        }

        /// <summary>
        /// Called when the AI won the rock-paper-scissors.
        /// </summary>
        /// <returns>True if the AI should begin first, false otherwise.</returns>
        public bool OnSelectHand()
        {
            return Executor.OnSelectHand();
        }

        /// <summary>
        /// Called when any player draw card.
        /// </summary>
        public void OnDraw(int player)
        {
            Executor.OnDraw(player);
        }

        /// <summary>
        /// Called when it's a new turn.
        /// </summary>
        public void OnNewTurn()
        {
            _activatedCards.Clear();
            Executor.OnNewTurn();
        }

        /// <summary>
        /// Called when it's a new phase.
        /// </summary>
        public void OnNewPhase()
        {
            m_selector.Clear();
            m_position.Clear();
            m_selector_pointer = -1;
            m_materialSelector = null;
            m_materialSelectorHint = 0;
            m_option = -1;
            m_yesno = -1;
            m_announce = 0;
           
            m_place = 0;
            if (Duel.Player == 0 && Duel.Phase == DuelPhase.Draw)
            {
                _dialogs.SendNewTurn();
            }
            Executor.OnNewPhase();
            CheckSurrender();
        }

        public void OnMove(ClientCard card, int previousControler, int previousLocation, int currentControler, int currentLocation)
        {
            Executor.OnMove(card, previousControler, previousLocation, currentControler, currentLocation);
        }

        /// <summary>
        /// Called when the AI got attack directly.
        /// </summary>
        public void OnDirectAttack(ClientCard card)
        {
            _dialogs.SendOnDirectAttack(card.Name);
            CheckSurrender();
        }

        /// <summary>
        /// Called when a chain is executed.
        /// </summary>
        /// <param name="card">Card who is chained.</param>
        /// <param name="player">Player who is currently chaining.</param>
        public void OnChaining(ClientCard card, int player)
        {
            Executor.OnChaining(player,card);
        }

        public void OnChainSolved(int chainIndex)
        {
            Executor.OnChainSolved(chainIndex);
        }

        /// <summary>
        /// Called when card is successfully special summoned.
        /// Used on monsters that can only special summoned once per turn.
        /// </summary>
        public void OnSpSummoned()
        {
            Executor.OnSpSummoned();
        }
        
        /// <summary>
        /// Called when a chain has been solved.
        /// </summary>
        public void OnChainEnd()
        {
            m_selector.Clear();
            m_selector_pointer = -1;
            Executor.OnChainEnd();
            CheckSurrender();
        }

        /// <summary>
        /// Called when receiving annouce
        /// </summary>
        /// <param name="player">Player who announce.</param>
        /// <param name="data">Annouced info.</param>
        public void OnReceivingAnnouce(int player, int data)
        {
            Executor.OnReceivingAnnouce(player, data);
        }

        /// <summary>
        /// Called when the AI has to do something during the battle phase.
        /// </summary>
        /// <param name="battle">Informations about usable cards.</param>
        /// <returns>A new BattlePhaseAction containing the action to do.</returns>
        public BattlePhaseAction OnSelectBattleCmd(BattlePhase battle)
        {
            Executor.SetBattle(battle);
            BattlePhaseAction a35Action;
            if (TryA35SelectBattleCmd(battle, out a35Action))
                return a35Action;

            foreach (CardExecutor exec in Executor.Executors)
            {
                if (exec.Type == ExecutorType.GoToMainPhase2 && battle.CanMainPhaseTwo && exec.Func()) // check if should enter main phase 2 directly
                {
                    return ToMainPhase2();
                }
                if (exec.Type == ExecutorType.GoToEndPhase && battle.CanEndPhase && exec.Func()) // check if should enter end phase directly
                {
                    return ToEndPhase();
                }
                for (int i = 0; i < battle.ActivableCards.Count; ++i)
                {
                    ClientCard card = battle.ActivableCards[i];
                    if (ShouldExecute(exec, card, ExecutorType.Activate, battle.ActivableDescs[i]))
                    {
                        _dialogs.SendChaining(card.Name);
                        return new BattlePhaseAction(BattlePhaseAction.BattleAction.Activate, card.ActionIndex);
                    }
                }
            }

            // Sort the attackers and defenders, make monster with higher attack go first.
            List<ClientCard> attackers = new List<ClientCard>(battle.AttackableCards);
            attackers.Sort(CardContainer.CompareCardAttack);
            attackers.Reverse();

            List<ClientCard> defenders = new List<ClientCard>(Duel.Fields[1].GetMonsters());
            defenders.Sort(CardContainer.CompareDefensePower);
            defenders.Reverse();

            // Let executor decide which card should attack first.
            ClientCard selected = Executor.OnSelectAttacker(attackers, defenders);
            if (selected != null && attackers.Contains(selected))
            {
                attackers.Remove(selected);
                attackers.Insert(0, selected);
            }

            // Check for the executor.
            BattlePhaseAction result = Executor.OnBattle(attackers, defenders);
            if (result != null)
                return result;

            if (attackers.Count == 0)
                return ToMainPhase2();

            if (defenders.Count == 0)
            {
                // Attack with the monster with the lowest attack first
                ClientCard attacker = attackers[attackers.Count - 1];
                return Attack(attacker, null);
            }
            else
            {
                for (int k = 0; k < attackers.Count; ++k)
                {
                    ClientCard attacker = attackers[k];
                    attacker.IsLastAttacker = (k == attackers.Count - 1);
                    result = Executor.OnSelectAttackTarget(attacker, defenders);
                    if (result != null)
                        return result;
                }
            }

            if (!battle.CanMainPhaseTwo)
                return Attack(attackers[0], (defenders.Count == 0) ? null : defenders[0]);

            return ToMainPhase2();
        }

        /// <summary>
        /// Called when the AI has to select one or more cards.
        /// </summary>
        /// <param name="cards">List of available cards.</param>
        /// <param name="min">Minimal quantity.</param>
        /// <param name="max">Maximal quantity.</param>
        /// <param name="hint">The hint message of the select.</param>
        /// <param name="cancelable">True if you can return an empty list.</param>
        /// <returns>A new list containing the selected cards.</returns>
        public IList<ClientCard> OnSelectCard(IList<ClientCard> cards, int min, int max, int hint, bool cancelable)
        {
            if (_a35 != null)
            {
                IList<ClientCard> a35Selected;
                if (TryUseQueuedCardSelection(cards, min, max, hint, out a35Selected))
                    return a35Selected;

                if (hint == HintMsg.AttackTarget && cancelable)
                    return new List<ClientCard>();

                if (TryA35SelectCards(cards, min, max, hint, cancelable, out a35Selected))
                    return a35Selected;

                A35StrictFailure("select_card");
                return SelectFirstCards(cards, min);
            }

            // Check for the executor.
            IList<ClientCard> result = Executor.OnSelectCard(cards, min, max, hint, cancelable);
            if (result != null)
                return result;

            if (hint == HintMsg.SpSummon && min == 1 && max > min) // pendulum summon
            {
                result = Executor.OnSelectPendulumSummon(cards, max);
                if (result != null)
                    return result;
            }

            CardSelector selector = null;
            if (hint == HintMsg.FusionMaterial || hint == HintMsg.SynchroMaterial || hint == HintMsg.XyzMaterial || hint == HintMsg.LinkMaterial)
            {
                if (m_materialSelector != null)
                {
                    //Logger.DebugWriteLine("m_materialSelector");
                    selector = m_materialSelector;
                }
                else
                {
                    if (hint == HintMsg.FusionMaterial)
                        result = Executor.OnSelectFusionMaterial(cards, min, max);
                    if (hint == HintMsg.SynchroMaterial)
                        result = Executor.OnSelectSynchroMaterial(cards, 0, min, max);
                    if (hint == HintMsg.XyzMaterial)
                        result = Executor.OnSelectXyzMaterial(cards, min, max);
                    if (hint == HintMsg.LinkMaterial)
                        result = Executor.OnSelectLinkMaterial(cards, min, max);

                    if (result != null)
                        return result;

                    // Update the next selector.
                    selector = GetSelectedCards();
                }
            }
            else
            {
                if (m_materialSelector != null && hint == m_materialSelectorHint)
                {
                    //Logger.DebugWriteLine("m_materialSelector hint match");
                    selector = m_materialSelector;
                }
                else
                {
                    // Update the next selector.
                    selector = GetSelectedCards();
                }
            }

            // If we selected a card, use this card.
            if (selector != null)
                return selector.Select(cards, min, max);

            // Always select the first available cards and choose the minimum.
            IList<ClientCard> selected = new List<ClientCard>();

            if (hint == HintMsg.AttackTarget && cancelable) return selected;

            if (cards.Count >= min)
            {
                for (int i = 0; i < min; ++i)
                    selected.Add(cards[i]);
            }
            return selected;
        }

        /// <summary>
        /// Called when the AI can chain (activate) a card.
        /// </summary>
        /// <param name="cards">List of activable cards.</param>
        /// <param name="descs">List of effect descriptions.</param>
        /// <param name="forced">You can't return -1 if this param is true.</param>
        /// <param name="timing">Current hint timing</param>
        /// <returns>Index of the activated card or -1.</returns>
        public int OnSelectChain(IList<ClientCard> cards, IList<int> descs, bool forced, int timing = -1)
        {
            int a35Result;
            if (TryA35SelectChain(cards, descs, forced, timing, out a35Result))
                return a35Result;

            Executor.OnSelectChain(cards);
            foreach (CardExecutor exec in Executor.Executors)
            {
                for (int i = 0; i < cards.Count; ++i)
                {
                    ClientCard card = cards[i];
                    if (ShouldExecute(exec, card, ExecutorType.Activate, descs[i], timing))
                    {
                        _dialogs.SendChaining(card.Name);
                        return i;
                    }
                }
            }
            // If we're forced to chain, we chain the first card. However don't do anything.
            return forced ? 0 : -1;
        }
        
        /// <summary>
        /// Called when the AI has to use one or more counters.
        /// </summary>
        /// <param name="type">Type of counter to use.</param>
        /// <param name="quantity">Quantity of counter to select.</param>
        /// <param name="cards">List of available cards.</param>
        /// <param name="counters">List of available counters.</param>
        /// <returns>List of used counters.</returns>
        public IList<int> OnSelectCounter(int type, int quantity, IList<ClientCard> cards, IList<int> counters)
        {
            // Always select the first available counters.
            int[] used = new int[counters.Count];
            int i = 0;
            while (quantity > 0)
            {
                if (counters[i] >= quantity)
                {
                    used[i] = quantity;
                    quantity = 0;
                }
                else
                {
                    used[i] = counters[i];
                    quantity -= counters[i];
                }
                i++;
            }
            return used;
        }

        /// <summary>
        /// Called when the AI has to sort cards.
        /// </summary>
        /// <param name="cards">Cards to sort.</param>
        /// <returns>List of sorted cards.</returns>
        public IList<ClientCard> OnCardSorting(IList<ClientCard> cards)
        {

            IList<ClientCard> result = Executor.OnCardSorting(cards);
            if (result != null)
                return result;
            result = new List<ClientCard>();
            // TODO: use selector
            result = cards.ToList();
            return result;
        }

        /// <summary>
        /// Called when the AI has to choose to activate or not an effect.
        /// </summary>
        /// <param name="card">Card to activate.</param>
        /// <returns>True for yes, false for no.</returns>
        public bool OnSelectEffectYn(ClientCard card, int desc)
        {
            bool a35Result;
            if (TryA35SelectEffectYn(card, desc, out a35Result))
                return a35Result;

            foreach (CardExecutor exec in Executor.Executors)
            {
                if (ShouldExecute(exec, card, ExecutorType.Activate, desc))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Called when the AI has to do something during the main phase.
        /// </summary>
        /// <param name="main">A lot of informations about the available actions.</param>
        /// <returns>A new MainPhaseAction containing the action to do.</returns>
        public MainPhaseAction OnSelectIdleCmd(MainPhase main)
        {
            Executor.SetMain(main);
            CheckSurrender();
            MainPhaseAction a35Action;
            if (TryA35SelectIdleCmd(main, out a35Action))
                return a35Action;

            foreach (CardExecutor exec in Executor.Executors)
            {
            	if (exec.Type == ExecutorType.GoToEndPhase && main.CanEndPhase && exec.Func()) // check if should enter end phase directly
                {
                    _dialogs.SendEndTurn();
                    return new MainPhaseAction(MainPhaseAction.MainAction.ToEndPhase);
                }
                if (exec.Type==ExecutorType.GoToBattlePhase && main.CanBattlePhase && exec.Func()) // check if should enter battle phase directly
                {
                    return new MainPhaseAction(MainPhaseAction.MainAction.ToBattlePhase);
                }
                // NOTICE: GoToBattlePhase and GoToEndPhase has no "card" can be accessed to ShouldExecute(), so instead use exec.Func() to check ...
                // enter end phase and enter battle pahse is in higher priority. 

                for (int i = 0; i < main.ActivableCards.Count; ++i)
                {
                    ClientCard card = main.ActivableCards[i];
                    if (ShouldExecute(exec, card, ExecutorType.Activate, main.ActivableDescs[i]))
                    {
                        _dialogs.SendActivate(card.Name);
                        return new MainPhaseAction(MainPhaseAction.MainAction.Activate, card.ActionActivateIndex[main.ActivableDescs[i]]);
                    }
                }
                foreach (ClientCard card in main.MonsterSetableCards)
                {
                    if (ShouldExecute(exec, card, ExecutorType.MonsterSet))
                    {
                        _dialogs.SendSetMonster();
                        return new MainPhaseAction(MainPhaseAction.MainAction.SetMonster, card.ActionIndex);
                    }
                }
                foreach (ClientCard card in main.ReposableCards)
                {
                    if (ShouldExecute(exec, card, ExecutorType.Repos))
                        return new MainPhaseAction(MainPhaseAction.MainAction.Repos, card.ActionIndex);
                }
                foreach (ClientCard card in main.SpecialSummonableCards)
                {
                    if (ShouldExecute(exec, card, ExecutorType.SpSummon))
                    {
                        _dialogs.SendSummon(card.Name);
                        return new MainPhaseAction(MainPhaseAction.MainAction.SpSummon, card.ActionIndex);
                    }
                }
                foreach (ClientCard card in main.SummonableCards)
                {
                    if (ShouldExecute(exec, card, ExecutorType.Summon))
                    {
                        _dialogs.SendSummon(card.Name);
                        return new MainPhaseAction(MainPhaseAction.MainAction.Summon, card.ActionIndex);
                    }
                    if (ShouldExecute(exec, card, ExecutorType.SummonOrSet))
                    {
                        if (main.MonsterSetableCards.Contains(card) && Executor.OnSelectMonsterSummonOrSet(card))
                        {
                            _dialogs.SendSetMonster();
                            return new MainPhaseAction(MainPhaseAction.MainAction.SetMonster, card.ActionIndex);
                        }
                        _dialogs.SendSummon(card.Name);
                        return new MainPhaseAction(MainPhaseAction.MainAction.Summon, card.ActionIndex);
                    }
                }
                foreach (ClientCard card in main.SpellSetableCards)
                {
                    if (ShouldExecute(exec, card, ExecutorType.SpellSet))
                        return new MainPhaseAction(MainPhaseAction.MainAction.SetSpell, card.ActionIndex);
                }
            }

            if (main.CanBattlePhase && Duel.Fields[0].HasAttackingMonster())
                return new MainPhaseAction(MainPhaseAction.MainAction.ToBattlePhase);

            _dialogs.SendEndTurn();
            return new MainPhaseAction(MainPhaseAction.MainAction.ToEndPhase); 
        }

        /// <summary>
        /// Called when the AI has to select an option.
        /// </summary>
        /// <param name="options">List of available options.</param>
        /// <returns>Index of the selected option.</returns>
        public int OnSelectOption(IList<int> options)
        {
            if (_a35 != null)
            {
                if (m_option != -1 && m_option < options.Count)
                    return m_option;

                int a35Selected;
                if (TryA35SelectOption(options, out a35Selected))
                    return a35Selected;

                A35StrictFailure("select_option");
                return 0;
            }

            int result = Executor.OnSelectOption(options);
            if (result != -1)
                return result;

            if (m_option != -1 && m_option < options.Count)
                return m_option;

            return 0; // Always select the first option.
        }

        public int OnSelectPlace(int cardId, int player, CardLocation location, int available)
        {
            int selector_selected = m_place;
            m_place = 0;

            if (_a35 != null)
            {
                if ((selector_selected & available) > 0)
                    return selector_selected & available;

                int a35Selected;
                if (TryA35SelectPlace(cardId, player, location, available, out a35Selected))
                    return a35Selected;

                A35StrictFailure("select_place");
                return FirstAvailablePlace(available);
            }

            int executor_selected = Executor.OnSelectPlace(cardId, player, location, available);

            if ((executor_selected & available) > 0)
                return executor_selected & available;
            if ((selector_selected & available) > 0)
                return selector_selected & available;

            // TODO: LinkedZones

            return 0;
        }

        /// <summary>
        /// Called when the AI has to select a card position.
        /// </summary>
        /// <param name="cardId">Id of the card to position on the field.</param>
        /// <param name="positions">List of available positions.</param>
        /// <returns>Selected position.</returns>
        public CardPosition OnSelectPosition(int cardId, IList<CardPosition> positions)
        {
            if (_a35 != null)
            {
                CardPosition queuedPosition;
                if (TryGetSelectedPosition(out queuedPosition) && positions.Contains(queuedPosition))
                    return queuedPosition;

                CardPosition a35Selected;
                if (TryA35SelectPosition(cardId, positions, out a35Selected))
                    return a35Selected;

                A35StrictFailure("select_position");
                return positions[0];
            }

            CardPosition selector_selected = GetSelectedPosition();

            CardPosition executor_selected = Executor.OnSelectPosition(cardId, positions);

            // Selects the selected position if available, the first available otherwise.
            if (positions.Contains(executor_selected))
                return executor_selected;
            if (positions.Contains(selector_selected))
                return selector_selected;

            return positions[0];
        }

        /// <summary>
        /// Called when the AI has to tribute for a synchro monster or ritual monster.
        /// </summary>
        /// <param name="cards">Available cards.</param>
        /// <param name="sum">Result of the operation.</param>
        /// <param name="min">Minimum cards.</param>
        /// <param name="max">Maximum cards.</param>
        /// <param name="mode">True for exact equal.</param>
        /// <returns></returns>
        public IList<ClientCard> OnSelectSum(IList<ClientCard> cards, int sum, int min, int max, int hint, bool mode)
        {
            IList<ClientCard> selected = Executor.OnSelectSum(cards, sum, min, max, hint, mode);
            if (selected != null)
            {
                return selected;
            }

            if (hint == HintMsg.Release || hint == HintMsg.SynchroMaterial)
            {
                if (m_materialSelector != null)
                {
                    selected = m_materialSelector.Select(cards, min, max);
                }
                else
                {
                    switch (hint)
                    {
                        case HintMsg.SynchroMaterial:
                            selected = Executor.OnSelectSynchroMaterial(cards, sum, min, max);
                            break;
                        case HintMsg.Release:
                            selected = Executor.OnSelectRitualTribute(cards, sum, min, max);
                            break;
                    }
                }
                if (selected != null)
                {
                    int s1 = 0, s2 = 0;
                    foreach (ClientCard card in selected)
                    {
                        s1 += card.OpParam1;
                        s2 += (card.OpParam2 != 0) ? card.OpParam2 : card.OpParam1;
                    }
                    if ((mode && (s1 == sum || s2 == sum)) || (!mode && (s1 >= sum || s2 >= sum)))
                    {
                        return selected;
                    }
                }
            }

            if (mode)
            {
                // equal

                if (sum == 0 && min == 0)
                {
                    return new List<ClientCard>();
                }

                if (min <= 1)
                {
                    // try special level first
                    foreach (ClientCard card in cards)
                    {
                        if (card.OpParam2 == sum)
                        {
                            return new[] { card };
                        }
                    }
                    // try level equal
                    foreach (ClientCard card in cards)
                    {
                        if (card.OpParam1 == sum)
                        {
                            return new[] { card };
                        }
                    }
                }

                // try all
                int s1 = 0, s2 = 0;
                foreach (ClientCard card in cards)
                {
                    s1 += card.OpParam1;
                    s2 += (card.OpParam2 != 0) ? card.OpParam2 : card.OpParam1;
                }
                if (s1 == sum || s2 == sum)
                {
                    return cards;
                }

                // try all combinations
                int i = (min <= 1) ? 2 : min;
                while (i <= max && i <= cards.Count)
                {
                    IEnumerable<IEnumerable<ClientCard>> combos = CardContainer.GetCombinations(cards, i);

                    foreach (IEnumerable<ClientCard> combo in combos)
                    {
                        Logger.DebugWriteLine("--");
                        s1 = 0;
                        s2 = 0;
                        foreach (ClientCard card in combo)
                        {
                            s1 += card.OpParam1;
                            s2 += (card.OpParam2 != 0) ? card.OpParam2 : card.OpParam1;
                        }
                        if (s1 == sum || s2 == sum)
                        {
                            return combo.ToList();
                        }
                    }
                    i++;
                }
            }
            else
            {
                // larger
                if (min <= 1)
                {
                    // try special level first
                    foreach (ClientCard card in cards)
                    {
                        if (card.OpParam2 >= sum)
                        {
                            return new[] { card };
                        }
                    }
                    // try level equal
                    foreach (ClientCard card in cards)
                    {
                        if (card.OpParam1 >= sum)
                        {
                            return new[] { card };
                        }
                    }
                }

                // try all combinations
                int i = (min <= 1) ? 2 : min;
                while (i <= max && i <= cards.Count)
                {
                    IEnumerable<IEnumerable<ClientCard>> combos = CardContainer.GetCombinations(cards, i);

                    foreach (IEnumerable<ClientCard> combo in combos)
                    {
                        Logger.DebugWriteLine("----");
                        int s1 = 0, s2 = 0;
                        foreach (ClientCard card in combo)
                        {
                            s1 += card.OpParam1;
                            s2 += (card.OpParam2 != 0) ? card.OpParam2 : card.OpParam1;
                        }
                        if (s1 >= sum || s2 >= sum)
                        {
                            return combo.ToList();
                        }
                    }
                    i++;
                }
            }

            Logger.WriteErrorLine("Fail to select sum.");
            return new List<ClientCard>();
        }

        /// <summary>
        /// Called when the AI has to tribute one or more cards.
        /// </summary>
        /// <param name="cards">List of available cards.</param>
        /// <param name="min">Minimal quantity.</param>
        /// <param name="max">Maximal quantity.</param>
        /// <param name="hint">The hint message of the select.</param>
        /// <param name="cancelable">True if you can return an empty list.</param>
        /// <returns>A new list containing the tributed cards.</returns>
        public IList<ClientCard> OnSelectTribute(IList<ClientCard> cards, int min, int max, int hint, bool cancelable)
        {
            if (_a35 != null)
            {
                IList<ClientCard> a35Selected;
                if (TryA35SelectCards(cards, min, max, hint, cancelable, out a35Selected))
                    return a35Selected;

                A35StrictFailure("select_tribute");
            }

            // Always choose the minimum and lowest atk.
            List<ClientCard> sorted = new List<ClientCard>();
            sorted.AddRange(cards);
            sorted.Sort(CardContainer.CompareCardAttack);

            IList<ClientCard> selected = new List<ClientCard>();

            for (int i = 0; i < min && i < sorted.Count; ++i)
                selected.Add(sorted[i]);

            return selected;
        }

        /// <summary>
        /// Called when the AI has to select yes or no.
        /// </summary>
        /// <param name="desc">Id of the question.</param>
        /// <returns>True for yes, false for no.</returns>
        public bool OnSelectYesNo(int desc)
        {
            if (m_yesno != -1)
                return m_yesno > 0;
            if (_a35 != null)
            {
                bool a35Selected;
                if (TryA35SelectYesNo(desc, out a35Selected))
                    return a35Selected;

                A35StrictFailure("select_yes_no");
                return false;
            }
            return Executor.OnSelectYesNo(desc);
        }

        /// <summary>
        /// Called when the AI has to select if to continue attacking when replay.
        /// </summary>
        /// <returns>True for yes, false for no.</returns>
        public bool OnSelectBattleReplay()
        {
            if (_a35 != null)
            {
                bool a35Selected;
                if (TryA35SelectYesNo(HintMsg.AttackTarget, out a35Selected))
                    return a35Selected;

                A35StrictFailure("select_battle_replay");
                return false;
            }
            return Executor.OnSelectBattleReplay();
        }

        /// <summary>
        /// Called when the AI has to declare a card.
        /// </summary>
        /// <param name="avail">Available card's ids.</param>
        /// <returns>Id of the selected card.</returns>
        public int OnAnnounceCard(IList<int> avail)
        {
            int selected = Executor.OnAnnounceCard(avail);
            if (avail.Contains(selected))
                return selected;
            if (avail.Contains(m_announce))
                return m_announce;
            else if (m_announce > 0)
                Logger.WriteErrorLine("Pre-announced card cant be used: " + m_announce);
            return avail[0];
        }

        // _ Others functions _
        // Those functions are used by the AI behavior.

        
        private CardSelector m_materialSelector;
        private int m_materialSelectorHint;
        private int m_place;
        private int m_option;
        private int m_number;
        private int m_announce;
        private int m_yesno;
        private IList<CardAttribute> m_attributes = new List<CardAttribute>();
        private IList<CardSelector> m_selector = new List<CardSelector>();
        private IList<CardPosition> m_position = new List<CardPosition>();
        private int m_selector_pointer = -1;
        private IList<CardRace> m_races = new List<CardRace>();

        public void SelectCard(ClientCard card)
        {
            m_selector_pointer = m_selector.Count();
            m_selector.Add(new CardSelector(card));
        }

        public void SelectCard(IList<ClientCard> cards)
        {
            m_selector_pointer = m_selector.Count();
            m_selector.Add(new CardSelector(cards));
        }

        public void SelectCard(int cardId)
        {
            m_selector_pointer = m_selector.Count();
            m_selector.Add(new CardSelector(cardId));
        }

        public void SelectCard(IList<int> ids)
        {
            m_selector_pointer = m_selector.Count();
            m_selector.Add(new CardSelector(ids));
        }

        public void SelectCard(params int[] ids)
        {
            m_selector_pointer = m_selector.Count();
            m_selector.Add(new CardSelector(ids));
        }

        public void SelectCard(CardLocation loc)
        {
            m_selector_pointer = m_selector.Count();
            m_selector.Add(new CardSelector(loc));
        }

        public void SelectNextCard(ClientCard card)
        {
            if (m_selector_pointer == -1)
            {
                Logger.WriteErrorLine("Error: Call SelectNextCard() before SelectCard()");
                m_selector_pointer = 0;
            }
            m_selector.Insert(m_selector_pointer, new CardSelector(card));
        }

        public void SelectNextCard(IList<ClientCard> cards)
        {
            if (m_selector_pointer == -1)
            {
                Logger.WriteErrorLine("Error: Call SelectNextCard() before SelectCard()");
                m_selector_pointer = 0;
            }
            m_selector.Insert(m_selector_pointer, new CardSelector(cards));
        }

        public void SelectNextCard(int cardId)
        {
            if (m_selector_pointer == -1)
            {
                Logger.WriteErrorLine("Error: Call SelectNextCard() before SelectCard()");
                m_selector_pointer = 0;
            }
            m_selector.Insert(m_selector_pointer, new CardSelector(cardId));
        }

        public void SelectNextCard(IList<int> ids)
        {
            if (m_selector_pointer == -1)
            {
                Logger.WriteErrorLine("Error: Call SelectNextCard() before SelectCard()");
                m_selector_pointer = 0;
            }
            m_selector.Insert(m_selector_pointer, new CardSelector(ids));
        }

        public void SelectNextCard(params int[] ids)
        {
            if (m_selector_pointer == -1)
            {
                Logger.WriteErrorLine("Error: Call SelectNextCard() before SelectCard()");
                m_selector_pointer = 0;
            }
            m_selector.Insert(m_selector_pointer, new CardSelector(ids));
        }

        public void SelectNextCard(CardLocation loc)
        {
            if (m_selector_pointer == -1)
            {
                Logger.WriteErrorLine("Error: Call SelectNextCard() before SelectCard()");
                m_selector_pointer = 0;
            }
            m_selector.Insert(m_selector_pointer, new CardSelector(loc));
        }

        public void SelectThirdCard(ClientCard card)
        {
            if (m_selector_pointer == -1)
            {
                Logger.WriteErrorLine("Error: Call SelectThirdCard() before SelectCard()");
                m_selector_pointer = 0;
            }
            m_selector.Insert(m_selector_pointer, new CardSelector(card));
        }

        public void SelectThirdCard(IList<ClientCard> cards)
        {
            if (m_selector_pointer == -1)
            {
                Logger.WriteErrorLine("Error: Call SelectThirdCard() before SelectCard()");
                m_selector_pointer = 0;
            }
            m_selector.Insert(m_selector_pointer, new CardSelector(cards));
        }

        public void SelectThirdCard(int cardId)
        {
            if (m_selector_pointer == -1)
            {
                Logger.WriteErrorLine("Error: Call SelectThirdCard() before SelectCard()");
                m_selector_pointer = 0;
            }
            m_selector.Insert(m_selector_pointer, new CardSelector(cardId));
        }

        public void SelectThirdCard(IList<int> ids)
        {
            if (m_selector_pointer == -1)
            {
                Logger.WriteErrorLine("Error: Call SelectThirdCard() before SelectCard()");
                m_selector_pointer = 0;
            }
            m_selector.Insert(m_selector_pointer, new CardSelector(ids));
        }

        public void SelectThirdCard(params int[] ids)
        {
            if (m_selector_pointer == -1)
            {
                Logger.WriteErrorLine("Error: Call SelectThirdCard() before SelectCard()");
                m_selector_pointer = 0;
            }
            m_selector.Insert(m_selector_pointer, new CardSelector(ids));
        }

        public void SelectThirdCard(CardLocation loc)
        {
            if (m_selector_pointer == -1)
            {
                Logger.WriteErrorLine("Error: Call SelectThirdCard() before SelectCard()");
                m_selector_pointer = 0;
            }
            m_selector.Insert(m_selector_pointer, new CardSelector(loc));
        }

        public void SelectMaterials(ClientCard card, int hint = 0)
        {
            m_materialSelector = new CardSelector(card);
            m_materialSelectorHint = hint;
        }

        public void SelectMaterials(IList<ClientCard> cards, int hint = 0)
        {
            m_materialSelector = new CardSelector(cards);
            m_materialSelectorHint = hint;
        }

        public void SelectMaterials(int cardId, int hint = 0)
        {
            m_materialSelector = new CardSelector(cardId);
            m_materialSelectorHint = hint;
        }

        public void SelectMaterials(IList<int> ids, int hint = 0)
        {
            m_materialSelector = new CardSelector(ids);
            m_materialSelectorHint = hint;
        }

        public void SelectMaterials(CardLocation loc, int hint = 0)
        {
            m_materialSelector = new CardSelector(loc);
            m_materialSelectorHint = hint;
        }

        public void CleanSelectMaterials()
        {
            m_materialSelector = null;
            m_materialSelectorHint = 0;
        }

        public bool HaveSelectedCards()
        {
            return m_selector.Count > 0 || m_materialSelector != null;
        }

        public CardSelector GetSelectedCards()
        {
            CardSelector selected = null;
            if (m_selector.Count > 0)
            {
                selected = m_selector[m_selector.Count - 1];
                m_selector.RemoveAt(m_selector.Count - 1);
            }
            return selected;
        }

        public CardPosition GetSelectedPosition()
        {
            CardPosition selected = CardPosition.FaceUpAttack;
            if (m_position.Count > 0)
            {
                selected = m_position[0];
                m_position.RemoveAt(0);
            }
            return selected;
        }

        public void SelectPosition(CardPosition pos)
        {
            m_position.Add(pos);
        }

        public void SelectPlace(int zones)
        {
            m_place = zones;
        }

        public void SelectOption(int opt)
        {
            m_option = opt;
        }

        public void SelectNumber(int number)
        {
            m_number = number;
        }

        public void SelectAttribute(CardAttribute attribute)
        {
            m_attributes.Clear();
            m_attributes.Add(attribute);
        }

        public void SelectAttributes(CardAttribute[] attributes)
        {
            m_attributes.Clear();
            foreach (CardAttribute attribute in attributes)
                m_attributes.Add(attribute);
        }

        public void SelectRace(CardRace race)
        {
            m_races.Clear();
            m_races.Add(race);
        }

        public void SelectRaces(CardRace[] races)
        {
            m_races.Clear();
            foreach (CardRace race in races)
                m_races.Add(race);
        }

        public void SelectAnnounceID(int id)
        {
            m_announce = id;
        }

        public void SelectYesNo(bool opt)
        {
            m_yesno = opt ? 1 : 0;
        }

        /// <summary>
        /// Called when the AI has to declare a number.
        /// </summary>
        /// <param name="numbers">List of available numbers.</param>
        /// <returns>Index of the selected number.</returns>
        public int OnAnnounceNumber(IList<int> numbers)
        {
            if (numbers.Contains(m_number))
                return numbers.IndexOf(m_number);

            return Program.Rand.Next(0, numbers.Count); // Returns a random number.
        }

        /// <summary>
        /// Called when the AI has to declare one or more attributes.
        /// </summary>
        /// <param name="count">Quantity of attributes to declare.</param>
        /// <param name="attributes">List of available attributes.</param>
        /// <returns>A list of the selected attributes.</returns>
        public virtual IList<CardAttribute> OnAnnounceAttrib(int count, IList<CardAttribute> attributes)
        {
            IList<CardAttribute> foundAttributes = m_attributes.Where(attributes.Contains).ToList();
            if (foundAttributes.Count > 0)
                return foundAttributes;

            return attributes; // Returns the first available Attribute.
        }

        /// <summary>
        /// Called when the AI has to declare one or more races.
        /// </summary>
        /// <param name="count">Quantity of races to declare.</param>
        /// <param name="races">List of available races.</param>
        /// <returns>A list of the selected races.</returns>
        public virtual IList<CardRace> OnAnnounceRace(int count, IList<CardRace> races)
        {
            IList<CardRace> foundRaces = m_races.Where(races.Contains).ToList();
            if (foundRaces.Count > 0)
                return foundRaces;

            return races; // Returns the first available Races.
        }

        private bool TryA35SelectIdleCmd(MainPhase main, out MainPhaseAction action)
        {
            action = null;
            if (_a35 == null)
                return false;

            var candidates = new List<A35ActionCandidate<Func<MainPhaseAction>>>();
            foreach (ClientCard card in main.ActivableCards)
            {
                int desc = GetDescription(main.ActivableCards, main.ActivableDescs, card);
                ClientCard selectedCard = card;
                int selectedDesc = desc;
                if (!CanA35Activate(selectedCard, selectedDesc))
                    continue;
                int selectedActionIndex = GetMainActivateActionIndex(selectedCard, selectedDesc);
                candidates.Add(new A35ActionCandidate<Func<MainPhaseAction>>(
                    A35Action("activate", selectedCard, selectedDesc, selectedActionIndex),
                    () =>
                    {
                        CommitA35Activation(selectedCard, selectedDesc);
                        _dialogs.SendActivate(selectedCard.Name);
                        return new MainPhaseAction(MainPhaseAction.MainAction.Activate, selectedActionIndex);
                    }
                ));
            }
            foreach (ClientCard card in main.MonsterSetableCards)
            {
                ClientCard selectedCard = card;
                candidates.Add(new A35ActionCandidate<Func<MainPhaseAction>>(
                    A35Action("set_monster", selectedCard, -1, selectedCard.ActionIndex[(int)MainPhaseAction.MainAction.SetMonster]),
                    () =>
                    {
                        _dialogs.SendSetMonster();
                        return new MainPhaseAction(MainPhaseAction.MainAction.SetMonster, selectedCard.ActionIndex);
                    }
                ));
            }
            foreach (ClientCard card in main.ReposableCards)
            {
                ClientCard selectedCard = card;
                candidates.Add(new A35ActionCandidate<Func<MainPhaseAction>>(
                    A35Action("repos", selectedCard, -1, selectedCard.ActionIndex[(int)MainPhaseAction.MainAction.Repos]),
                    () => new MainPhaseAction(MainPhaseAction.MainAction.Repos, selectedCard.ActionIndex)
                ));
            }
            foreach (ClientCard card in main.SpecialSummonableCards)
            {
                ClientCard selectedCard = card;
                candidates.Add(new A35ActionCandidate<Func<MainPhaseAction>>(
                    A35Action("special_summon", selectedCard, -1, selectedCard.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon]),
                    () =>
                    {
                        _dialogs.SendSummon(selectedCard.Name);
                        return new MainPhaseAction(MainPhaseAction.MainAction.SpSummon, selectedCard.ActionIndex);
                    }
                ));
            }
            foreach (ClientCard card in main.SummonableCards)
            {
                ClientCard selectedCard = card;
                candidates.Add(new A35ActionCandidate<Func<MainPhaseAction>>(
                    A35Action("summon", selectedCard, -1, selectedCard.ActionIndex[(int)MainPhaseAction.MainAction.Summon]),
                    () =>
                    {
                        _dialogs.SendSummon(selectedCard.Name);
                        return new MainPhaseAction(MainPhaseAction.MainAction.Summon, selectedCard.ActionIndex);
                    }
                ));
            }
            foreach (ClientCard card in main.SpellSetableCards)
            {
                ClientCard selectedCard = card;
                candidates.Add(new A35ActionCandidate<Func<MainPhaseAction>>(
                    A35Action("set_spell", selectedCard, -1, selectedCard.ActionIndex[(int)MainPhaseAction.MainAction.SetSpell]),
                    () => new MainPhaseAction(MainPhaseAction.MainAction.SetSpell, selectedCard.ActionIndex)
                ));
            }
            if (main.CanBattlePhase)
            {
                candidates.Add(new A35ActionCandidate<Func<MainPhaseAction>>(
                    A35Action("to_battle_phase"),
                    () => new MainPhaseAction(MainPhaseAction.MainAction.ToBattlePhase)
                ));
            }
            if (main.CanEndPhase)
            {
                candidates.Add(new A35ActionCandidate<Func<MainPhaseAction>>(
                    A35Action("to_end_phase"),
                    () =>
                    {
                        _dialogs.SendEndTurn();
                        return new MainPhaseAction(MainPhaseAction.MainAction.ToEndPhase);
                    }
                ));
            }

            Func<MainPhaseAction> selected;
            if (!_a35.TrySelect("select_idle", candidates, A35Context(candidates.Count), out selected) || selected == null)
            {
                A35StrictFailure("select_idle");
                action = new MainPhaseAction(MainPhaseAction.MainAction.ToEndPhase);
                return true;
            }
            action = selected();
            return action != null;
        }

        private bool TryA35SelectBattleCmd(BattlePhase battle, out BattlePhaseAction action)
        {
            action = null;
            if (_a35 == null)
                return false;

            var candidates = new List<A35ActionCandidate<Func<BattlePhaseAction>>>();
            for (int i = 0; i < battle.ActivableCards.Count; i++)
            {
                ClientCard selectedCard = battle.ActivableCards[i];
                int selectedDesc = i < battle.ActivableDescs.Count ? battle.ActivableDescs[i] : -1;
                if (!CanA35Activate(selectedCard, selectedDesc))
                    continue;
                int selectedActionIndex = selectedCard.ActionIndex[(int)BattlePhaseAction.BattleAction.Activate];
                candidates.Add(new A35ActionCandidate<Func<BattlePhaseAction>>(
                    A35Action("activate", selectedCard, selectedDesc, selectedActionIndex),
                    () =>
                    {
                        CommitA35Activation(selectedCard, selectedDesc);
                        _dialogs.SendChaining(selectedCard.Name);
                        return new BattlePhaseAction(BattlePhaseAction.BattleAction.Activate, selectedCard.ActionIndex);
                    }
                ));
            }

            List<ClientCard> defenders = new List<ClientCard>(Duel.Fields[1].GetMonsters());
            foreach (ClientCard attacker in battle.AttackableCards)
            {
                ClientCard selectedAttacker = attacker;
                if (defenders.Count == 0)
                {
                    candidates.Add(new A35ActionCandidate<Func<BattlePhaseAction>>(
                        A35AttackAction(selectedAttacker, null),
                        () => Attack(selectedAttacker, null)
                    ));
                }
                else
                {
                    foreach (ClientCard defender in defenders)
                    {
                        ClientCard selectedDefender = defender;
                        candidates.Add(new A35ActionCandidate<Func<BattlePhaseAction>>(
                            A35AttackAction(selectedAttacker, selectedDefender),
                            () => Attack(selectedAttacker, selectedDefender)
                        ));
                    }
                }
            }
            if (battle.CanMainPhaseTwo)
            {
                candidates.Add(new A35ActionCandidate<Func<BattlePhaseAction>>(
                    A35Action("to_main_phase_two"),
                    ToMainPhase2
                ));
            }
            if (battle.CanEndPhase)
            {
                candidates.Add(new A35ActionCandidate<Func<BattlePhaseAction>>(
                    A35Action("to_end_phase"),
                    ToEndPhase
                ));
            }

            Func<BattlePhaseAction> selected;
            if (!_a35.TrySelect("select_battle", candidates, A35Context(candidates.Count), out selected) || selected == null)
            {
                A35StrictFailure("select_battle");
                action = ToEndPhase();
                return true;
            }
            action = selected();
            return action != null;
        }

        private bool TryA35SelectChain(IList<ClientCard> cards, IList<int> descs, bool forced, int timing, out int selectedIndex)
        {
            selectedIndex = forced ? 0 : -1;
            if (_a35 == null)
                return false;

            var candidates = new List<A35ActionCandidate<Func<int>>>();
            for (int i = 0; i < cards.Count; i++)
            {
                int index = i;
                ClientCard selectedCard = cards[i];
                int selectedDesc = i < descs.Count ? descs[i] : -1;
                if (!CanA35Activate(selectedCard, selectedDesc, timing))
                    continue;
                candidates.Add(new A35ActionCandidate<Func<int>>(
                    A35Action("activate", selectedCard, selectedDesc, index),
                    () =>
                    {
                        CommitA35Activation(selectedCard, selectedDesc, timing);
                        _dialogs.SendChaining(selectedCard.Name);
                        return index;
                    }
                ));
            }
            if (!forced)
            {
                candidates.Add(new A35ActionCandidate<Func<int>>(
                    A35Action("pass"),
                    () => -1
                ));
            }

            var context = A35Context(candidates.Count);
            context["forced"] = forced;
            context["timing"] = timing;
            Func<int> selected;
            if (!_a35.TrySelect("select_chain", candidates, context, out selected) || selected == null)
            {
                A35StrictFailure("select_chain");
                selectedIndex = forced ? 0 : -1;
                return true;
            }
            selectedIndex = selected();
            return true;
        }

        private bool TryA35SelectEffectYn(ClientCard card, int desc, out bool selected)
        {
            selected = false;
            if (_a35 == null)
                return false;

            bool canActivate = CanA35Activate(card, desc);
            var candidates = new List<A35ActionCandidate<Func<bool>>>
            {
                new A35ActionCandidate<Func<bool>>(A35Action("no", card, desc), () => false)
            };
            if (canActivate)
            {
                candidates.Insert(0, new A35ActionCandidate<Func<bool>>(
                    A35Action("yes", card, desc),
                    () =>
                    {
                        CommitA35Activation(card, desc);
                        return true;
                    }
                ));
            }
            var context = A35Context(candidates.Count);
            context["description"] = desc;
            context["card"] = _a35.BuildCard(card, desc);
            Func<bool> selectedFactory;
            if (!_a35.TrySelect("select_effect_yn", candidates, context, out selectedFactory) || selectedFactory == null)
            {
                A35StrictFailure("select_effect_yn");
                selected = false;
                return true;
            }
            selected = selectedFactory();
            return true;
        }

        private bool TryUseQueuedCardSelection(IList<ClientCard> cards, int min, int max, int hint, out IList<ClientCard> selected)
        {
            selected = null;
            CardSelector selector = null;
            if (m_selector.Count > 0)
            {
                selector = GetSelectedCards();
            }
            else if (m_materialSelector != null && (m_materialSelectorHint == 0 || hint == m_materialSelectorHint))
            {
                selector = m_materialSelector;
            }

            if (selector == null)
                return false;

            selected = selector.Select(cards, min, max);
            return selected != null;
        }

        private bool TryA35SelectCards(IList<ClientCard> cards, int min, int max, int hint, bool cancelable, out IList<ClientCard> selected)
        {
            selected = new List<ClientCard>();
            if (_a35 == null || cards == null)
                return false;

            List<ClientCard> pool = cards.Where(card => card != null).ToList();
            int targetCount = A35CardSelectionTargetCount(pool, min, max, hint, cancelable);
            if (targetCount <= 0)
                return cancelable || min <= 0;

            while (selected.Count < targetCount && pool.Count > 0)
            {
                var candidates = new List<A35ActionCandidate<ClientCard>>();
                for (int i = 0; i < pool.Count; i++)
                {
                    ClientCard card = pool[i];
                    var action = A35Action("select_card", card, hint, i);
                    action["hint"] = hint;
                    candidates.Add(new A35ActionCandidate<ClientCard>(action, card));
                }

                var context = A35Context(candidates.Count);
                context["hint"] = hint;
                context["minimum"] = min;
                context["maximum"] = max;
                context["target_count"] = targetCount;
                context["selected_count"] = selected.Count;
                context["cancelable"] = cancelable;

                ClientCard choice;
                if (!_a35.TrySelect("select_card", candidates, context, out choice) || choice == null)
                    return false;

                selected.Add(choice);
                pool.Remove(choice);
            }

            return selected.Count >= min || (cancelable && selected.Count == 0);
        }

        private int A35CardSelectionTargetCount(IList<ClientCard> cards, int min, int max, int hint, bool cancelable)
        {
            if (cards == null || cards.Count == 0)
                return 0;
            int cappedMax = Math.Max(0, Math.Min(max, cards.Count));
            int cappedMin = Math.Max(0, Math.Min(min, cappedMax));
            if (cappedMax == 0)
                return 0;

            if (ShouldA35SelectMaximumCards(cards, hint))
                return cappedMax;
            if (cappedMin == 0 && cancelable && !ShouldA35UseOptionalCardSelection(cards, hint))
                return 0;
            return Math.Max(1, cappedMin);
        }

        private bool ShouldA35SelectMaximumCards(IList<ClientCard> cards, int hint)
        {
            bool hasOpponentCard = cards.Any(card => card != null && card.Controller == 1);
            bool allOpponentCards = cards.Count > 0 && cards.All(card => card != null && card.Controller == 1);
            bool hasDeckOrExtra = cards.Any(card => card != null && (card.Location == CardLocation.Deck || card.Location == CardLocation.Extra));

            if (hint == HintMsg.SpSummon || hint == HintMsg.AddToHand || hint == HintMsg.ToField)
                return true;
            if ((hint == HintMsg.Destroy || hint == HintMsg.Remove || hint == HintMsg.ToGrave || hint == HintMsg.ReturnToHand || hint == HintMsg.ToDeck || hint == HintMsg.Disable) && allOpponentCards)
                return true;
            if ((hint == HintMsg.AddToHand || hint == HintMsg.Set) && hasDeckOrExtra)
                return true;
            return hasOpponentCard && (hint == HintMsg.Destroy || hint == HintMsg.Remove || hint == HintMsg.Disable);
        }

        private bool ShouldA35UseOptionalCardSelection(IList<ClientCard> cards, int hint)
        {
            if (ShouldA35SelectMaximumCards(cards, hint))
                return true;
            if (hint == HintMsg.AttackTarget)
                return cards.Any(card => card != null && card.Controller == 1);
            return hint == HintMsg.AddToHand || hint == HintMsg.SpSummon || hint == HintMsg.ToField || hint == HintMsg.Control;
        }

        private IList<ClientCard> SelectFirstCards(IList<ClientCard> cards, int min)
        {
            IList<ClientCard> selected = new List<ClientCard>();
            if (cards == null)
                return selected;
            for (int i = 0; i < min && i < cards.Count; i++)
                selected.Add(cards[i]);
            return selected;
        }

        private bool TryA35SelectOption(IList<int> options, out int selectedIndex)
        {
            selectedIndex = 0;
            if (_a35 == null || options == null || options.Count == 0)
                return false;

            var candidates = new List<A35ActionCandidate<int>>();
            for (int i = 0; i < options.Count; i++)
            {
                var action = A35Action("select_option", null, -1, i);
                action["option"] = options[i];
                candidates.Add(new A35ActionCandidate<int>(action, i));
            }

            int choice;
            if (!_a35.TrySelect("select_option", candidates, A35Context(candidates.Count), out choice))
                return false;
            selectedIndex = choice;
            return choice >= 0 && choice < options.Count;
        }

        private bool TryA35SelectPlace(int cardId, int player, CardLocation location, int available, out int selectedPlace)
        {
            selectedPlace = FirstAvailablePlace(available);
            if (_a35 == null || available == 0)
                return false;

            var candidates = new List<A35ActionCandidate<int>>();
            Dictionary<string, object> card = A35CardFromId(cardId);
            for (int zone = 0; zone < 32; zone++)
            {
                int place = 1 << zone;
                if ((available & place) == 0)
                    continue;
                var action = A35Action("select_place", null, -1, candidates.Count);
                action["place"] = place;
                action["zone_index"] = zone;
                if (card != null)
                    action["card"] = card;
                candidates.Add(new A35ActionCandidate<int>(action, place));
            }

            if (candidates.Count == 0)
                return false;

            var context = A35Context(candidates.Count);
            context["card_id"] = cardId;
            context["target_player"] = player;
            context["location"] = (int)location;
            context["available"] = available;

            int choice;
            if (!_a35.TrySelect("select_place", candidates, context, out choice))
                return false;
            selectedPlace = choice & available;
            return selectedPlace != 0;
        }

        private int FirstAvailablePlace(int available)
        {
            for (int zone = 0; zone < 32; zone++)
            {
                int place = 1 << zone;
                if ((available & place) != 0)
                    return place;
            }
            return 0;
        }

        private bool TryA35SelectPosition(int cardId, IList<CardPosition> positions, out CardPosition selectedPosition)
        {
            selectedPosition = positions == null || positions.Count == 0 ? 0 : positions[0];
            if (_a35 == null || positions == null || positions.Count == 0)
                return false;

            var candidates = new List<A35ActionCandidate<CardPosition>>();
            Dictionary<string, object> card = A35CardFromId(cardId);
            for (int i = 0; i < positions.Count; i++)
            {
                var action = A35Action(A35PositionActionName(positions[i]), null, -1, i);
                action["position"] = (int)positions[i];
                if (card != null)
                    action["card"] = card;
                candidates.Add(new A35ActionCandidate<CardPosition>(action, positions[i]));
            }

            var context = A35Context(candidates.Count);
            context["card_id"] = cardId;
            CardPosition choice;
            if (!_a35.TrySelect("select_position", candidates, context, out choice))
                return false;
            selectedPosition = choice;
            return positions.Contains(choice);
        }

        private string A35PositionActionName(CardPosition position)
        {
            switch (position)
            {
                case CardPosition.FaceUpAttack: return "faceup_attack";
                case CardPosition.FaceUpDefence: return "faceup_defense";
                case CardPosition.FaceDownAttack: return "facedown_attack";
                case CardPosition.FaceDownDefence: return "facedown_defense";
                default: return "select_position";
            }
        }

        private bool TryA35SelectYesNo(int desc, out bool selected)
        {
            selected = false;
            if (_a35 == null)
                return false;

            var candidates = new List<A35ActionCandidate<bool>>
            {
                new A35ActionCandidate<bool>(A35Action("yes"), true),
                new A35ActionCandidate<bool>(A35Action("no"), false)
            };
            var context = A35Context(candidates.Count);
            context["description"] = desc;

            bool choice;
            if (!_a35.TrySelect("select_yes_no", candidates, context, out choice))
                return false;
            selected = choice;
            return true;
        }

        private bool TryGetSelectedPosition(out CardPosition selected)
        {
            selected = 0;
            if (m_position.Count == 0)
                return false;
            selected = m_position[0];
            m_position.RemoveAt(0);
            return true;
        }

        private Dictionary<string, object> A35CardFromId(int cardId)
        {
            if (cardId == 0)
                return null;

            var data = YGOSharp.OCGWrapper.NamedCard.Get(cardId);
            if (data == null)
                return null;

            return new Dictionary<string, object>
            {
                ["code"] = cardId,
                ["controller"] = 0,
                ["location"] = 0,
                ["sequence"] = -1,
                ["position"] = 0,
                ["type"] = (int)data.Type,
                ["attack"] = data.Attack,
                ["defense"] = data.Defense,
                ["level"] = data.Level,
                ["rank"] = 0,
                ["extra"] = 0,
                ["attribute"] = 0,
                ["race"] = 0,
                ["known"] = true
            };
        }

        private void A35StrictFailure(string decisionKind)
        {
            Logger.WriteLine("[A35] strict failure: no valid decision for " + decisionKind + "; surrendering instead of using WindBot fallback.");
            try
            {
                _dialogs.SendSurrender();
                Game.Surrender();
            }
            catch (Exception ex)
            {
                Logger.WriteLine("[A35] strict failure surrender failed: " + ex.Message);
            }
        }

        private Dictionary<string, object> A35Action(string name, ClientCard card = null, int description = -1, int actionIndex = -1)
        {
            var action = new Dictionary<string, object>
            {
                ["name"] = name
            };
            if (actionIndex >= 0)
                action["index"] = actionIndex;
            if (card != null && _a35 != null)
                action["card"] = _a35.BuildCard(card, description);
            if (description >= 0)
                action["description"] = description;
            return action;
        }

        private Dictionary<string, object> A35AttackAction(ClientCard attacker, ClientCard defender)
        {
            var action = A35Action("attack", attacker, -1, attacker.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack]);
            action["direct"] = defender == null;
            if (defender != null && _a35 != null)
                action["target"] = _a35.BuildCard(defender);
            return action;
        }

        private Dictionary<string, object> A35Context(int candidateCount)
        {
            return new Dictionary<string, object>
            {
                ["candidate_count"] = candidateCount
            };
        }

        private int GetDescription(IList<ClientCard> cards, IList<int> descs, ClientCard card)
        {
            int index = cards.IndexOf(card);
            if (index >= 0 && index < descs.Count)
                return descs[index];
            return -1;
        }

        private void RegisterActivation(ClientCard card)
        {
            if (card == null || card.Id == 0)
                return;

            int count = card.IsDisabled() ? 3 : 1;
            if (!_activatedCards.ContainsKey(card.Id))
                _activatedCards.Add(card.Id, count);
            else
                _activatedCards[card.Id] += count;
        }

        private bool CanA35Activate(ClientCard card, int desc = -1, int timing = -1)
        {
            if (card == null)
                return false;

            Executor.SetCard(ExecutorType.Activate, card, desc, timing);
            if (card.Id == 0)
                return true;
            if (_activatedCards.ContainsKey(card.Id) && _activatedCards[card.Id] >= 9)
                return false;
            return Executor.OnPreActivate(card);
        }

        private void CommitA35Activation(ClientCard card, int desc = -1, int timing = -1)
        {
            Executor.SetCard(ExecutorType.Activate, card, desc, timing);
            RegisterActivation(card);
        }

        private int GetMainActivateActionIndex(ClientCard card, int desc)
        {
            if (card == null)
                return 0;
            if (desc >= 0 && card.ActionActivateIndex.ContainsKey(desc))
                return card.ActionActivateIndex[desc];
            return card.ActionIndex[(int)MainPhaseAction.MainAction.Activate];
        }

        public BattlePhaseAction Attack(ClientCard attacker, ClientCard defender)
        {
            Executor.SetCard(0, attacker, -1);
            if (defender != null)
            {
                string cardName = defender.Name ?? "monster";
                attacker.ShouldDirectAttack = false;
                _dialogs.SendAttack(attacker.Name, cardName);
                SelectCard(defender);
            }
            else
            {
                attacker.ShouldDirectAttack = true;
                _dialogs.SendDirectAttack(attacker.Name);
            }
            return new BattlePhaseAction(BattlePhaseAction.BattleAction.Attack, attacker.ActionIndex);
        }

        public BattlePhaseAction ToEndPhase()
        {
            _dialogs.SendEndTurn();
            return new BattlePhaseAction(BattlePhaseAction.BattleAction.ToEndPhase);
        }
        public BattlePhaseAction ToMainPhase2()
        {
            return new BattlePhaseAction(BattlePhaseAction.BattleAction.ToMainPhaseTwo);
        }

        private bool ShouldExecute(CardExecutor exec, ClientCard card, ExecutorType type, int desc = -1, int timing = -1)
        {
            Executor.SetCard(type, card, desc, timing);
            if (card.Id != 0 && type == ExecutorType.Activate)
            {
                if (_activatedCards.ContainsKey(card.Id) && _activatedCards[card.Id] >= 9)
                    return false;
                if (!Executor.OnPreActivate(card))
                    return false;
            }
            bool result = card != null && exec.Type == type &&
                (exec.CardId == -1 || exec.CardId == card.Id) &&
                (exec.Func == null || exec.Func());
            if (card.Id != 0 && type == ExecutorType.Activate && result)
                RegisterActivation(card);
            return result;
        }
    }
}
