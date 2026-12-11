namespace NameCheck;

/// <summary>
/// The methods Unity calls by name on a MonoBehaviour, ScriptableObject,
/// Editor, EditorWindow or StateMachineBehaviour, and the
/// ISerializationCallbackReceiver methods. One list for every tool that needs
/// it: HiddenMessages (check 25) reports one that hides a base class's
/// method, tools/format/RenameMembers (NameGuards, which compiles these
/// sources) refuses to rename one or to rename a method to one, and
/// tools/format/SourceProof (IlMoves) refuses to move one into a helper
/// without a forwarder.
/// </summary>
internal static class UnityMessages
{
	public static readonly IReadOnlySet<string> Names = new HashSet<string>(StringComparer.Ordinal)
	{
		"Awake", "Start", "Update", "FixedUpdate", "LateUpdate", "OnEnable", "OnDisable", "OnDestroy", "OnValidate", "Reset",
		"OnApplicationFocus", "OnApplicationPause", "OnApplicationQuit", "OnLevelWasLoaded",
		"OnTriggerEnter", "OnTriggerExit", "OnTriggerStay", "OnCollisionEnter", "OnCollisionExit", "OnCollisionStay",
		"OnTriggerEnter2D", "OnTriggerExit2D", "OnTriggerStay2D", "OnCollisionEnter2D", "OnCollisionExit2D", "OnCollisionStay2D",
		"OnControllerColliderHit", "OnJointBreak", "OnJointBreak2D", "OnParticleCollision", "OnParticleTrigger", "OnParticleSystemStopped",
		"OnParticleUpdateJobScheduled", "OnBecameVisible", "OnBecameInvisible", "OnWillRenderObject", "OnPreCull", "OnPreRender",
		"OnPostRender", "OnRenderObject", "OnRenderImage", "OnGUI", "OnDrawGizmos", "OnDrawGizmosSelected",
		"OnMouseDown", "OnMouseDrag", "OnMouseEnter", "OnMouseExit", "OnMouseOver", "OnMouseUp", "OnMouseUpAsButton",
		"OnAnimatorIK", "OnAnimatorMove", "OnAudioFilterRead", "OnTransformChildrenChanged", "OnTransformParentChanged",
		"OnBeforeTransformParentChanged", "OnRectTransformDimensionsChange", "OnCanvasGroupChanged", "OnCanvasHierarchyChanged",
		"OnDidApplyAnimationProperties", "OnServerInitialized", "OnConnectedToServer", "OnDisconnectedFromServer",
		"OnInspectorGUI", "OnSceneGUI", "OnHeaderGUI", "OnPreviewGUI", "HasPreviewGUI", "OnFocus", "OnLostFocus",
		"OnHierarchyChange", "OnProjectChange", "OnSelectionChange", "OnInspectorUpdate", "CreateGUI", "OnBeforeSerialize",
		"OnAfterDeserialize", "OnStateEnter", "OnStateExit", "OnStateUpdate", "OnStateMove", "OnStateIK",
		"OnStateMachineEnter", "OnStateMachineExit",
	};
}
