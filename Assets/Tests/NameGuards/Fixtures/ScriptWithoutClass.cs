// A deliberately broken fixture for ScriptBindingTests. BrokenScripts.prefab
// uses this file as a component's script, but it declares no class, as after
// a MonoBehaviour moves to another file and leaves its old file (and GUID)
// behind. Unity cannot create the component.
