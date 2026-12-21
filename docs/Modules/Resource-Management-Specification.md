# Resource Management Specification

**Версия:** Draft 1.0  
**Статус:** Module contract draft

## 1. Назначение и границы

Resource Management отвечает за runtime identity, loading, lifetime, caching, dependency tracking and streaming игровых ресурсов. Asset Pipeline отвечает за импорт и преобразование исходных файлов в engine-ready assets. Эти обязанности разделены.

## 2. Resource identity and metadata

- Каждый asset имеет стабильный UUID, независимый от пути и имени файла.
- Asset record содержит type_id, schema_version, source/import version, content hash, dependency list and import metadata.
- Путь — location, не identity.
- Renaming/moving asset не меняет UUID.
- Missing dependency создаёт диагностируемое unresolved reference.
- Subresources имеют стабильные IDs внутри owning asset.

## 3. Resource states

Unloaded → Queued → Loading → Ready; terminal/recoverable states: Failed, Missing, Unloading.

Переходы валидируются. Повторный запрос Ready ресурса возвращает существующий handle. Повторная загрузка не создаёт дублирующий GPU/audio/native object без явной версии ресурса.

## 4. Handles and ownership

- Пользовательские API работают через typed ResourceHandle<T>, а не raw pointers.
- Handle содержит generation validation; stale handle возвращает stable error.
- Resource manager владеет runtime allocation и release.
- Components retain typed handles; они не освобождают underlying resource самостоятельно.
- Resource reference lifetime учитывает scene/world ownership, streaming pins and active operations.
- GPU resources освобождаются через Renderer resource API; Audio resources — через Audio API.
- No raw backend pointers cross public module or Native ABI boundaries.

## 5. Async loading and streaming

- Load requests are asynchronous, cancellable and deduplicated by asset ID + import/runtime version.
- Priority classes: startup-critical, visible/near, background, prefetch.
- Queue and memory budgets are bounded.
- Streaming resources may be partially resident only if the resource type explicitly supports partial readiness.
- Cancellation semantics distinguish cancellation of one waiter from cancellation of shared underlying load.
- Failed resources return diagnostics; retry policy is explicit and bounded.
- UI receives progress events through IPC without blocking.

## 6. Cache and invalidation

- CPU cache and GPU/backend cache are distinct.
- Cache key includes asset UUID, content hash, importer version and target profile.
- Stale cache entries are invalidated deterministically.
- Memory pressure may evict unpinned resources by policy.
- Cache eviction never destroys a resource still referenced by an active operation.
- Device loss triggers backend resource re-creation from retained CPU/source data where possible.

## 7. Dependencies and hot reload

- Asset dependency graph is explicit and cycle-checked where cycles are not supported.
- Importer changes invalidate derived resources.
- Hot reload is staged: load new version, validate, switch handles at safe point, then retire old version.
- If new version fails, previous valid version remains active.
- Runtime reload policy can be disabled for release builds.

## 8. Diagnostics and errors

Stable categories: asset_not_found, type_mismatch, dependency_missing, import_version_mismatch, load_failed, resource_exhausted, stale_handle, cancelled, backend_unavailable.

Every failure includes asset UUID, operation ID and diagnostic ID where safe. Source file contents and private absolute paths are not exposed in telemetry.

## 9. Performance

- Deduplicate concurrent requests.
- Avoid blocking render/simulation threads on disk I/O.
- Bound load queue, decode memory and cache budgets.
- Track load latency, cache hit rate, memory residency, streaming stalls and failed dependencies.
- Define per-resource-type budgets during implementation benchmark phase.

## 10. Testing and acceptance

- stable UUID across rename/move;
- duplicate load deduplication;
- handle invalidation and generation checks;
- dependency failure and retry;
- cancellation with multiple waiters;
- cache invalidation after importer/content change;
- safe hot reload rollback;
- memory pressure eviction without use-after-free;
- GPU/audio device loss recovery;
- streaming latency and memory budget tests.

Acceptance: Resource Manager never exposes raw backend ownership, no stale handle can access freed data, and a failed reload cannot destroy the last valid resource.

## 11. Module lifecycle

Resource Manager starts after Platform.Contracts, Core and Serialization are validated. It registers resource types, opens the asset index, initializes caches and then accepts requests. Shutdown stops new loads, cancels or drains active operations, releases unpinned resources, closes the index and invalidates handles. Failure during startup rolls back opened stores and cache state.
## 12. Security boundary

- Resource paths are resolved only through Platform path/file capabilities; caller-supplied absolute paths are not authority.
- Resource Manager accepts processed outputs with validated metadata/hash; it does not execute importers or decode arbitrary source files in the Engine Host.
- Resource sizes, dimensions, dependency depth and concurrent loads are bounded before allocation.
- Asset IDs and handles are validated against registry generation and project identity.
- Missing/corrupt resources return diagnostics and safe fallback behavior; they do not silently alias another asset.
