using UnityEngine;

namespace RiseAndSwine.Tests.NameGuards.Probes
{
	// A component whose class is inside a namespace, for the component name
	// lookup probes. It lives in the test-only Probes assembly, which the game
	// does not reference.
	public class NamespacedLookupProbe : MonoBehaviour
	{
	}
}
