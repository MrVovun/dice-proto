# Psycho Dice — Trailer-Ready Checklist

Work from top to bottom. Do not start a phase until its **gate** is checked.

**Owners**

- **Codex** — code, gameplay events, animator wiring, scene integration, and validation
- **Visual** — model/clip selection, materials, animation cleanup, UI, audio, and trailer presentation

## Current production order

- [ ] Complete the Jester animation/audio pass using the existing scene character.
- [ ] Complete the Employee model integration and animation/audio pass.
- [ ] Return to gameplay tasks once both characters can idle and throw cleanly in a full run.
- [ ] Revisit final sound, animation, and camera timing during the trailer-polish pass.

## 0. Stable animation foundation

- [x] **Codex:** Make match cinematics deterministic and reset them between opponents.
- [x] **Codex:** Remove looping from one-shot kill animations.
- [x] **Codex:** Remove invalid Animator transitions and the empty `HitDustExplosion` event.
- [x] **Codex:** Wire the current Whisperer → Jester opponent sequence.
- [x] **Codex:** Add automatic playback of an Animator state named `Idle` when an opponent appears.
- [x] **Visual:** Test a new run: Whisperer first, Jester second, with each kill sequence playing exactly once.
- [x] **Visual:** Confirm there are no animation warnings or errors in the Console.

**Gate:** The two existing opponents complete a full run without animation errors.

## 1. Prepare the Employee model

- [ ] **Visual:** Confirm that the doctor/employee silhouette and face fit the intended art direction.
- [ ] **Visual:** Confirm the model's Asset Store/source license permits use in the shipped game and trailer.
- [ ] **Visual:** In the FBX Import Settings, open **Rig** and change **Animation Type** from `Generic` to `Humanoid`.
- [ ] **Visual:** Set **Avatar Definition** to `Create From This Model`, press **Apply**, then press **Configure**.
- [ ] **Visual:** Verify Unity shows a valid green Humanoid mapping and a believable T-pose.
- [ ] **Visual:** Check shoulders, elbows, wrists, fingers, knees, and feet for missing or twisted bones.
- [ ] **Visual:** Extract/remake the materials with URP/Lit and assign the supplied textures.
- [ ] **Visual:** Place the model at the opponent seat and adjust scale, rotation, and lighting.
- [ ] **Codex:** Create the Employee prefab and Animator Controller.
- [ ] **Codex:** Wire Employee into opponent visuals, animator lookup, and progression.

**Gate:** Employee is correctly scaled, fully textured, and reports a valid Humanoid Avatar. If the Avatar is invalid, repair/re-rig the model before downloading Mixamo clips.

## 2. Minimum character animation set

Export/download clips **without skin** after the Employee Avatar gate passes. Use in-place motion unless a clip genuinely needs root movement.

- [ ] **Visual:** Employee seated `Idle` loop.
- [ ] **Visual:** Whisperer seated `Idle` loop.
- [ ] **Visual:** Jester seated `Idle` loop.
- [ ] **Visual:** One reusable opponent `Declare` gesture.
- [ ] **Visual:** One reusable opponent `Roll`/throw gesture.
- [ ] **Visual:** One reusable `Bust` reaction.
- [ ] **Visual:** One reusable `RoundWin` reaction.
- [ ] **Visual:** One reusable `RoundLose` reaction.
- [ ] **Codex:** Add the states and transitions to each opponent controller.
- [ ] **Codex:** Trigger each state from the corresponding gameplay event.
- [ ] **Codex:** Ensure only `Idle` loops; all reactions return cleanly to `Idle`.

**Gate:** Every gameplay event produces one intentional animation and returns to idle without getting stuck.

## 3. Dice-throw presentation

- [ ] **Visual:** Make or choose a short opponent hand/arm throw gesture.
- [ ] **Visual:** Mark the exact visual release frame.
- [ ] **Codex:** Release the opponent die and apply its Rigidbody impulse on that frame; keep the die physics-driven.
- [ ] **Visual:** Create one short first-person player-hand throw animation using Unity Animation Rigging, Unity keyframes, or Blender.
- [ ] **Codex:** Connect the player-hand release frame to the existing dice launch.
- [ ] **Visual:** Check that hands never clip through the table, camera, or die.
- [ ] **Visual:** Add restrained camera shake and throw/impact audio.

**Gate:** The hand releases the die at the same instant that physics takes control, from both viewpoints.

## 4. Trailer polish and final QA

- [ ] **Visual:** Remove foot sliding, hand snapping, visible T-poses, and abrupt pose changes.
- [ ] **Visual:** Check all animations at the trailer camera distance, not only in the Inspector preview.
- [ ] **Visual:** Add small idle variation through timing, head direction, or an additive upper-body layer.
- [ ] **Visual:** Balance animation, camera, VFX, and audio timing for each trailer shot.
- [ ] **Visual:** Fine-tune music, ambience, idle, kill, and dice-roll volume levels and spatial blend.
- [ ] **Visual:** Fine-tune each character's kill-sound offset, kill-camera framing, and animation timing.
- [ ] **Codex:** Adjust timing hooks only where the source audio or animation cannot be aligned through the Inspector controls.
- [ ] **Codex:** Run a final audit for blank AnimationEvents, missing states, looping one-shots, and null opponent references.
- [ ] **Codex:** Run compile and EditMode tests with zero errors.
- [ ] **Visual:** Record one complete clean run before capturing individual trailer shots.

**Done means:** Employee, Whisperer, and Jester each idle convincingly, react to the game, throw a die cleanly, and never produce an animation-related Console error during a complete run.
