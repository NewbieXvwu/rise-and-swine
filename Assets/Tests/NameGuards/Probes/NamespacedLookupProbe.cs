using UnityEngine;

namespace RiseAndSwine.Tests.NameGuards.Probes
{
	/// <summary>A component in a namespace, for the component lookup tests.</summary>
	// A component whose class is inside a namespace, for the component name
	// lookup probes. It lives in the test-only Probes assembly, which the game
	// does not reference.
	public class NamespacedLookupProbe : MonoBehaviour
	{
	}
}
