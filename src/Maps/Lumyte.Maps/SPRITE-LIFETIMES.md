# Sprite ownership and submissions

Prepared raster styles borrow graphics resources. Never put GPU images inside
resource-independent vector TextLayout2D snapshots.

MapSpriteAtlasOwner.AdoptUploaded(texture, view, sampler, manifest) transfers exclusive
ownership on success only. Complete upload and staging retirement before adoption.
A failed validation leaves all arguments caller-owned. The owner allocates no GPU
storage and does not infer device memory budgets or wait for an unknown upload.

For every frame:
1. Reserve owner.BeginUse() before recording or preparing cached styles/draw lists.
2. Use lease.Sprites with MapLibreStyle.ParseWithRasterIcons (or retain the cached
   style under a new live lease of the SAME owner).
3. Attach the consuming submission with lease.AttachSubmission(submission).
4. Confirm submission completion, then lease.Retire() BEFORE disposing its handle.
   One lease covers at most one submission; reserve another lease for another submit.
5. Dispose the atlas owner only after all submitted/unsubmitted uses can retire.

If a wait is cancelled, the GPU may still be active. Do not unwind a submitted
lease and expect Dispose to release it: it deliberately throws while unconfirmed.
Drain WaitAsync without cancellation and retire before leaving the frame scope.
An unsubmitted abandoned preparation may Dispose/Retire its lease directly.
Keep failed/disposed-unconfirmed submission leases available for explicit host
recovery; device-loss force-release is not implemented. Owner DisposeAsync waits
for registered leases and cannot establish completion after their proof was lost.

Stop rejects new leases and waits for live ones, then disposes view, sampler and
texture. If disposal throws, repeat DisposeAsync: already successful resource
cleanup is not repeated. No resources are automatically released by map/style/
session disposal; ownership and submission accounting remain explicit.

Directly borrowed MapPreparedSprite remains available when the host already owns
equivalent GPU lifetime management. CPU MapLibreSpritePixels can be disposed after
a completed upload has independently established GPU content; no raster style
borrows CPU pixel storage.

## Namespaced multi-atlas frame catalogs

MapSpriteCatalogUse.Acquire(namespaceOwners) reserves all member uses before recording.
It supports1..16 namespaces,4096 total qualified images and an explicit flattened
metadata budget. Namespace default keeps image names; others produce id:name.
Qualified collisions (including default image names containing namespace prefixes)
reject instead of overwriting. The same owner under multiple namespace aliases is
pinned once. Preparation failure/cancellation rolls back all acquired unsubmitted
uses; original owners are never transferred to the catalog.

Pass catalog.Sprites to ParseWithRasterIcons, attach the consuming submission to the
catalog, then retire it after confirmed completion and BEFORE disposing the handle.
The same submission pins every distinct member atlas. Catalog disposal follows
the same unsubmitted/completed-only rules as single-atlas uses; cancelled/failed/
unconfirmed waits do not allow release. Keep handles and catalog available on
attachment/retirement errors; never force rollback a possibly submitted atlas.
Access after retirement begins rejects; pre-retirement references are borrowed,
not independent owners. Each atlas owner still stops/disposes independently.
