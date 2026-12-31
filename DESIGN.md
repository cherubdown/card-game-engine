# Design

## Goal

A reusable library that runs the rules of a card game. A game plugs in its cards and rules; the engine supplies everything that card games have in common. `card-game` is the first game built on it, and it must stay possible to build unrelated ones without changing the engine.

## The split

| Engine (knows no specific game) | A game, such as `card-game` |
|---|---|
| Cards, zones, players, turn flow | Card list, art, text, balance numbers |
| Validating and applying actions | Which actions exist and what they cost |
| Effect queue and triggers | The specific effects and keywords |
| Seeded shuffling, save, replay | Win conditions, decks, progression |
| Hidden-information views per player | Screens, animation, sound, input |
| Collections, deck limits, pack odds, trade rules | Accounts, database, web server |

Rule of thumb: if a second, very different card game could not use it, it goes in the game. The engine never imports from a game and never draws anything.

## Core concepts

- **Card definition**: the printed card. Static data with an id, plus whatever fields the game adds.
- **Card instance**: one physical copy in a match, with a unique id, owner, zone and changing state (counters such as damage).
- **Zone**: an ordered place that holds cards, such as deck, hand, discard or board. Each has an owner (or is shared), a visibility (everyone, owner, nobody) and an optional size limit. Games declare their own zones.
- **Match state**: players, zones, instances, current phase, random state. Holds no references to UI objects.
- **Action**: something a player asks to do, such as "play card 12 on target 4". It is a request and may be refused with a reason.
- **Event**: something that happened, such as "card moved" or "damage dealt". All state changes are recorded as events, which the UI animates from.
- **Effect**: a game-defined operation that produces events. Effects are queued and resolved one at a time.
- **Trigger**: "when event X happens, queue effect Y".
- **Turn resource**: something players spend that comes back by itself, such as mana. The game sets how much the pool grows each turn and, if it wants, a maximum. Games without costs leave it out.
- **Phase flow**: the game-declared order of phases and turns, and which actions each phase allows.

## How a move is processed

1. The UI, an AI or a remote player submits an action.
2. The engine checks turn, phase and the game's own legality rule. An illegal action changes nothing.
3. The action's effects enter the queue.
4. Each effect resolves, updates the state and records events. Triggers that match add more effects.
5. When the queue is empty, the game's end condition is checked.
6. If a rule asked for the next phase or turn, it starts now, and may queue more effects.
7. The caller gets the list of events.

All of this happens on a copy of the state. If a rule throws, the match stays as it was.

If an effect needs a choice part-way through ("discard a card"), resolution pauses with a pending choice and resumes on the answer. A limit on effects per action stops endless trigger loops.

## What a game plugs in

A single `GameDefinition` containing: card definitions, zones, turn resources, setup, phases, actions (legality and effects), effects, triggers, and an end condition. No subclassing of engine internals and no edits to the engine.

## Guarantees

- **Deterministic**: the same seed and actions always give the same match. This gives replays, reproducible bug reports and a path to online play.
- **Runs without graphics**: matches can run in tests or in bulk for balance checks.
- **No leaks**: each player's view omits the identity of cards they may not see.
- **Legal moves can be listed**: the UI can highlight playable cards and `GreedyBot` can play any game given a way to score a position.

## Proving it is plug-and-play

The engine's tests include two small, deliberately different games: a classic 52-card game (shared piles, no effects) and a small battler (costs, health, triggers). If either needs an engine change that only it uses, the split is wrong.

## First version leaves out

Networking, accounts, a card editor, visuals, simultaneous turns, and a text-based card scripting language.

Saves are the seed plus the list of actions. They only replay under the same rules, so a game that changes a card should finish or drop matches saved before the change.
