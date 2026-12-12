using UnityEngine;

namespace RiseAndSwine.Tests
{
	/// <summary>Holds references to a text the converter converts.</summary>
	// Holds references to a converted text in WorldTextLayoutTests'
	// ConverterKeepsPrefabInstanceReferences. The fields take a TextMesh before
	// the conversion and a TextMeshPro after it, as the game's fields do once
	// they are retyped. It is in a runtime test assembly because a component from
	// an Editor assembly cannot be added to a GameObject.
	public class WorldTextConverterTestHolder : MonoBehaviour
	{
		public Component text;

		public Transform label;
	}
}
