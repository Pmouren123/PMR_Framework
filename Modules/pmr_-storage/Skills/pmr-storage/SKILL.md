---
name: pmr-storage
description: Implement, configure, debug, or review the installed PMR Storage module, including provider selection, JSON, binary, PlayerPrefs, custom providers, paths, and persistence round trips.
---

# PMR Storage

Treat `Runtime/PMR_StorageSystem.cs` and the provider implementations in `Runtime` as authoritative. Consumers should acquire the System through `PMR_Framework.GetSystem<PMR_StorageSystem>()`.

## Provider Rules

- Initialization does not choose a default provider. Call `SwitchProvider` or `SetProvider` before using overloads without a `StorageBackend`.
- Overloads with an explicit backend lazily create and cache that backend without changing the selected default provider.
- Use `SaveModel` and `LoadModel` for PMR Models, or wrap the Model with `new ModelStorageSkill(model)` and call its `Save/Load` methods. Storage owns key selection and loaded-state application; the skill is only a convenience facade.
- Model persistence defaults to the concrete Model type name as its key. Pass an explicit stable key when a type may be renamed.
- Use `IPMR_StorageProvider` for a custom backend rather than branching `PMR_StorageSystem` call sites.
- The default file root is `Application.persistentDataPath/PMR_Saves`; pre-place the manager when its serialized path or PlayerPrefs prefix must differ.

## Safety

- Binary storage currently uses `BinaryFormatter`. Never read binary files from an untrusted source, and require stored types to satisfy its serialization contract.
- PlayerPrefs `ClearAll` calls application-wide `PlayerPrefs.DeleteAll`, not a prefix-scoped delete.
- Json uses Unity `JsonUtility` field rules; private fields, unsupported containers, and polymorphism do not become reliable automatically.
- `LoadModel` preserves the managed target instance and copies loaded state into it; it does not replace the Model registered by the Framework.

## Verification

Round-trip representative models through every affected backend. Check missing keys, overwrite, delete, clear scope, custom provider switching, explicit-backend cache behavior, invalid/corrupt data, and disposal.
