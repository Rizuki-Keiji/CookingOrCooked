# Fix: MissingReferenceException (SphereCollider destroyed)

Cause: every item has a trigger SphereCollider ("CombineZone"). When an item changed in place (glass filled at the
sink, pot emptied, fixtures re-bound each mission) CookingItem.Init() destroyed that collider and made a new one.
The Meta grab components had already cached the old collider and kept using it, so Unity threw the error.

Changes:
- CookingItem.cs: the CombineZone collider and the name label are now reused, never destroyed and recreated.
- ColliderCacheGuard.cs (new, auto-added to every item): each frame, removes destroyed colliders from any cached
  collider lists on the item's components, as a safety net.
- ItemMeshes.cs: rebuilt "Solids" colliders are removed immediately and pruned from caches.
- CookingManager.cs, StoveBurner.cs, RuntimeUI.cs: helper colliders that get removed are removed immediately
  (DestroyImmediate) before any grab component can cache them.
