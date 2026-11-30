using UnityEngine;

// A deliberately broken fixture for ScriptBindingTests: the class is not
// named like the file, as after renaming a MonoBehaviour class without its
// file, so BrokenScripts.prefab's reference to this script has no class.
public class ScriptRenamedAwayRenamed : MonoBehaviour
{
}
