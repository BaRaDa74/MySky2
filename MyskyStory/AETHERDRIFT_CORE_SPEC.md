# ⚙️ AETHERDRIFT CORE GAMEPLAY SPEC (Unified v1.0)

**Purpose:** This file replaces the old core gameplay specs. It defines the gameplay rules that every Aetherdrift story must follow. Story blueprints use these rules in the layout from `STORY_TEMPLATE.md`.

**Source:** Abstracted from `backup/CORE_GAMEPLAY_SPEC.md` (Retro Galaxy Mission) and `backup/chronal_echoes_story.md` (Chronal Echoes). Old names are retired.

---

## 1. CORE THEMATIC PILLARS
- **Genre:** Retro sci-fi space opera with existential drama. A blend of early 2000s space opera and high-stakes moral weight.
- **Aesthetic Core:** High-Concept Sci-Fi Minimalism — polygonal or wireframe geometry, crystallized structures, bioluminescent or layered glow, and phasing or flickering reality.
- **Tone:** Melancholy and atmospheric dread. No jump scares.
- **The Stakes:** The struggle is always between opposing philosophies — Order vs. Chaos, Knowledge vs. Safety, Truth vs. Stability — not a simple fight against an external enemy.

## 2. CORE MECHANICS
- **Resonance (Resource Pool):** A finite resource that stands for understanding, stability, or the power to assert a truth. The player earns it by reading and reconciling what they find. The player spends it on a defining choice, and the spend must be active and costly.
- **Drift (Threat Meter):** The main threat and progress tracker. It measures how far the local reality or system has degraded. The player's actions cause Drift, not just react to it.
  - **Minor Drift:** First sign of instability. Small hazards appear.
  - **Major Drift:** Danger grows. New hazards or narrative limits appear.
  - **Critical Drift:** Collapse or revelation. The sector or system fails.

## 3. CORE LOOP FLOW
1. **INVESTIGATE:** Enter a sector and observe the current state of the environment.
2. **CHOOSE:** Face an existential dilemma about self or reality. The choice costs **Resonance**.
3. **CONSEQUENCE:** Show the result:
   - *Stabilizing choice:* Spending Resonance may lower local Drift, but it uses up local understanding or raises Drift elsewhere.
   - *Difficult or refusing choice:* Not reconciling a truth, or choosing against one's own nature, raises Drift and pushes the place toward collapse or revelation.
4. **OBSERVE:** Deal with the resulting **Hazard** until the sector stabilizes or collapses.

## 4. ENDING STATES
1. **Total Assimilation / Order:** Total stability, with loss of self or freedom.
2. **Fractured Freedom / Chaos:** Survival by accepting instability or incomplete truth.
3. **Balanced Awakening:** A new, evolving state born from synthesis or acceptance.

## 5. SYSTEMIC CONSTRAINTS
- **Procedural Anchors:** Every generated sector must connect to a core conflict element.
- **Drift Propagation:** Local damage must create escalating, visible consequences across the system's memory.

## 6. STORY WORKFLOW
1. **Select Theme:** Pick a theme that is not in the covered list in `STORY_GENERATION_PROMPT.md`, or a clearly new angle.
2. **Write the Story:** Use `STORY_GENERATION_PROMPT.md` and follow `STORY_TEMPLATE.md`.
3. **Mark Coverage:** Add the theme as `STATUS: COMPLETE` in the new story's Theme Registry and in `MASTER_GAMEPLAY_LAYOUT.md`.
