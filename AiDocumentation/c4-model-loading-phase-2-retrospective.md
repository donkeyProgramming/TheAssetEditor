# C4 model loading — Phase 2 entry retrospective

## Phase 1 review

Phase 1 established typed resolution diagnostics and compatibility properties/constructors in `ModelAssetResolver` and `VariantMeshCompositionResolver`. Existing public resolver signatures, string diagnostics, and scene behavior remain intact. Phase 1 tests cover typed model/VMD diagnostics and compatibility results.

## Base architecture review

The baseline C4 view confirms that:

- `VariantMeshCompositionResolver` is responsible for candidate and VMD interpretation, then delegates RMV2/WsModel loading to `ModelAssetResolver`.
- `ModelAssetResolver` owns RMV2/WsModel discovery, geometry parsing, Lod/part material selection, and effective RMV2/WsModel material assembly.
- `Rmv2ModelNodeLoader` owns supported-mesh filtering, mesh-to-geometry conversion, and capability-material construction.
- GPU and capability concerns remain below scene conversion and should not be pulled into Phase 2 geometry stages.

## Replan for Phase 2

Phase 2 will add explicit, additive stage boundaries rather than replacing existing APIs:

1. A typed asset classifier identifies RMV2, WsModel, and VMD inputs.
2. A geometry stage resolves sibling/explicit WsModel geometry and parses RMV2 data while returning a geometry-only result. Unsupported RMV2 mesh/layout classification will move into this stage as typed diagnostics, while the existing scene loader continues to skip unsupported parts compatibly.
3. A Lod/part material stage consumes the parsed RMV2 and optional WsModel data and remains independent of capability/GPU material construction.
4. A pipeline composes those stages, and `ModelAssetResolver.Resolve()` remains a compatibility entry point.
5. VMD resolution remains the composition stage. Its candidate implementation may use the same classifier and model resolver, but it will not become a geometry parser.

No material-domain split, texture policy redesign, cache redesign, or Phases 3-6 behavior change is included.
