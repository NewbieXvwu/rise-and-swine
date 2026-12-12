using UnityEngine;

namespace RiseAndSwine.Tests.NameGuards.Probes
{
	/// <summary>The target the animation name guard tests break on purpose.</summary>
	// The component the animation name guard tests send events to and animate,
	// to prove the checks catch a missing method, a wrong signature, a renamed
	// field and a missing path.
	public class AnimationProbe : MonoBehaviour
	{
		public float value;

		private void Receive()
		{
		}

		private void ReceiveFloat(float parameter)
		{
		}

		private void TakesTwo(int first, int second)
		{
		}
	}
}
