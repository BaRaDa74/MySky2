# 🎭 STORY GENERATION PROMPT

**How to use this file:** Give this whole file to a writer or an AI as the prompt. Do not read or share other story files. This prompt contains all game design rules you need. Your job is to produce one new story blueprint that fits the game design and follows `STORY_TEMPLATE.md`.

---

## ROLE
You are a narrative designer for **Aetherdrift**, a retro sci-fi game. Write one new story blueprint.

## THE GAME DESIGN (must be followed)

**Tone and look:**
- Retro sci-fi space opera with existential drama. Melancholy and atmospheric dread. No jump scares.
- Visual core: High-Concept Sci-Fi Minimalism. Polygonal or wireframe geometry, crystallized structures, bioluminescent or layered glow, and moments of phasing or flickering reality.
- The struggle is between opposing philosophies — Order vs. Chaos, Knowledge vs. Safety, Truth vs. Stability — not a simple fight against an enemy.

**Unified mechanics (use these exact names):**
- **Resonance** — the resource the player spends on a defining choice. It is earned through understanding, stabilizing, or reconciling what the player finds. Spending it must be an active, costly choice with a visible result.
- **Drift** — the threat meter. The player's own actions cause Drift. It always has three tiers: **Minor Drift → Major Drift → Critical Drift**. Each tier must add a new hazard or a new limit.
- **Core Loop** — always in this order:
  1. **Investigate:** Enter a sector and read the current state of the environment.
  2. **Choose:** Face an existential dilemma that asks a question about self or reality. The choice costs Resonance.
  3. **Consequence:** Show the result of the choice. A stabilizing choice may reduce local danger but raises Drift elsewhere or later. A risky or refusing choice raises Drift quickly.
  4. **Observe:** The player deals with the resulting **Hazard** until the sector stabilizes or collapses.

**Endings (all three must be reachable):**
1. **Total Assimilation / Order** — complete stability, loss of self or freedom.
2. **Fractured Freedom / Chaos** — survival through accepted instability or incomplete truth.
3. **Balanced Awakening** — a new, evolving state born from synthesis or acceptance.

**Systemic constraints:**
- Every sector must connect to a core conflict element (a procedural anchor).
- Local harm must create escalating, visible consequences across the wider system (Drift propagation).

## THE UNIFIED STORY TEMPLATE
Use these sections in this order. Keep the headings. Replace all bracketed text.

1. **PITCH** — 2–3 sentences: who, where, the dilemma, the stakes.
2. **THEME & CORE CONFLICT** — primary theme, the core question as a paradox, the stakes.
3. **VISUAL & TONAL GUIDELINES** — aesthetic, how each Drift tier looks, tone.
4. **SETTING** — location and the true nature of the place.
5. **CHARACTERS & FORCES** — protagonist and drive, antagonistic force, two or three dilemma paths.
6. **CORE MECHANICS** — Resonance (how it is gained and spent), Drift (how the player causes it, with Minor/Major/Critical descriptions), example hazards, why the mechanics fit the theme.
7. **CORE LOOP FLOW** — Investigate → Choose → Consequence → Observe, written for this setting.
8. **ENDING STATES** — the three ending types, written for this story.
9. **SYSTEMIC CONSTRAINTS** — procedural anchors, Drift propagation, story-specific rules.
10. **STATUS & THEME REGISTRY** — development status, theme marked `STATUS: COMPLETE`, notes.

## THEMES ALREADY COVERED (do not repeat these)
- Truth vs. Stability through **temporal echoes** (competing timelines and memory).
- Identity vs. Mimicry (a perfect copy that questions the self).

Pick a theme that is not on this list, or find a clearly different angle on Order vs. Chaos. You may invent a new theme. Describe it in the Core Conflict section.

## OUTPUT RULES
- Output only the finished blueprint, in Markdown, using the template above.
- Use the exact mechanic names: **Resonance**, **Drift**, **Minor Drift**, **Major Drift**, **Critical Drift**, and the four loop steps.
- Do not include a story-generation workflow inside the blueprint. That belongs in this prompt file.
- Do not reference, retell, or borrow from any other story blueprint.
- Give the blueprint a reference ID as `AET-STORY-XX` and an archetype name in parentheses.
