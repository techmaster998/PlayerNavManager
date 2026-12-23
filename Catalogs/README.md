# Manager-owned transportation catalog

`Catalogs/transport-locations.tsv` is the Manager-side source of truth for the current Home Point (HP) and Survival Guide (SG) registry. It retains the existing `PNLOC1` schema and stable IDs (`hp:<index>` and `sg:<index>`). The checked-in starting catalog is the 219-entry candidate registry previously shipped by PlayerNav; it is not a claim that every candidate coordinate or NPC has been verified in retail.

## Workflow

1. Open Manager v0.3.21 or later and select the PlayerNav installation.
2. In Transportation, use **Load Manager catalog / graph** to inspect the Manager-owned registry and the current graph.
3. Use **Import addon catalog** only when intentionally bringing a newer `modules/transport-locations.tsv` from PlayerNav into the Manager source. The import is schema-validated before replacing the Manager copy.
4. Build the transportation graph from the existing PNAV mesh folder. The build reads this Manager catalog, fingerprints it into the graph header, and publishes the same catalog to PlayerNav's `modules/transport-locations.tsv` runtime path after the graph has been committed.
5. Reload PlayerNav. Its existing runtime registry and planner continue to consume the established PNLOC1 / PNTRANS graph formats.

The Manager does not rewrite PlayerNav's runtime unlock profile. Character-specific unlock observations remain local to PlayerNav.

## Scope and provenance

The current graph builder attaches HP/SG candidate endpoints to verified mesh floors, connects safe walking corridors, and connects validated zone gates. A mesh attachment verifies navigability at a coordinate; it does **not** prove that a provider NPC is currently spawned, targetable, unlocked, or available to a particular character.

The present PNLOC1 catalog is intentionally limited to HP and SG because that is the stable runtime contract currently understood by PlayerNav. It does not yet contain a general NPC directory or other transportation systems (Outposts, Unity, Voidwatch, Waypoints, Geomagnetic Founts, Abyssea, Escha, airships/boats, teleport services, etc.). Do not add guessed NPC IDs, positions, unlock rules, fees, or route edges to this file. Those systems need a separate versioned provider catalog with source/provenance fields and matching PlayerNav runtime support before they can be planned or executed safely.

## Next implementation stages

- Add a versioned provider catalog separate from PNLOC1, with stable provider IDs, provider type, zone, candidate coordinates, NPC identity evidence, destination, prerequisites/unlocks, currency/resource costs, and source confidence.
- Add Manager import/inspection tooling for observed NPC snapshots and trusted source datasets. Preserve source, timestamp/build, and confidence; never promote an unverified live observation into a permanent spawn guarantee.
- Extend graph baking to attach provider interaction points and model travel edges separately from walking edges.
- Extend PlayerNav's graph loader and Pareto planner to consume those provider edges while applying character-specific unlocks and resource caps.
- Keep runtime NPC lookup as a live identity/availability check before interaction; catalog data is route-planning evidence, not proof of presence.


## General provider catalog (Manager 0.3.22)

The separate `transport-providers.tsv` file uses the `PNPROV1` header and is intentionally empty until records have grounded source evidence. It is not a replacement for PNLOC1 and is not yet consumed by PlayerNav's runtime planner.

Each provider row has 20 tab-separated fields: `provider_id, type, method, npc_name, npc_id, zone, x, y, z, destination_zone, destination_id, unlock, prerequisite, resource, amount, confidence, evidence_kind, evidence_ref, status, observed_utc`. Blank x/y/z means no coordinate candidate is known; NPC ID -1 means unknown; destination zone -1 means unresolved. A verified record requires confidence >= 0.8 and a trusted/manual evidence reference. A retail NPC snapshot alone cannot establish permanent availability.

`observed-npcs.tsv` uses `PNOBS1` and stores timestamped observations with zone, live entity ID/index, observed name/position, capture source, and evidence reference. Imports are fully validated and atomically appended; duplicate snapshot IDs are rejected. Do not include character names or account identifiers.

Transportation > **Inspect provider catalog** validates and reports the provider count. **Import provider dataset** validates a PNPROV1 TSV before atomically replacing the Manager provider catalog. **Import NPC snapshots** imports a PNOBS1 TSV. These tools do not invent providers, promote candidates, or create graph edges. Provider interaction points and non-walking travel edges remain a later stage after evidence and PlayerNav graph support exist.
