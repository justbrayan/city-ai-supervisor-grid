# Human character designs — swap point

Drop the team's character designs here as prefabs, one per role. The simulation picks them up automatically
(`HumanFigures.Create`, `Assets/Scripts/Unity/HumanFigures.cs`); no code change is needed:

| File | Used for |
|---|---|
| `Pedestrian.prefab` | every pedestrian in Free Roam (variants: `Pedestrian1.prefab`, `Pedestrian2.prefab`, … are picked per person) |
| `RecoveryTechnician.prefab` | recovery technicians (Phase 4: incidents + recovery crews) |
| `GridOperator.prefab` | Grid operator, if shown in a scene |

Prefab convention (standard Unity humanoid): pivot at the feet, +Y up, facing +Z, real size in metres.
Each figure is scaled uniformly to the person's height (1.55–1.85 m for pedestrians), so its proportions are kept.

Until a prefab exists for a role, an **interim figure** built from primitives is used (clearly a placeholder:
see `HumanFigures.Interim`). [ASSUMPTION] The design files referenced in the spec were not attached to the
request, so the interim figure is still in use (2026-12-02).
