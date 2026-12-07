using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	/// <summary>Test-only holder for a serialized reference the converter must refuse.</summary>
	public sealed class LegacyAnimationReferenceProbe : MonoBehaviour
	{
		[SerializeField]
		private Object reference;

		public Object Reference
		{
			get => reference;
			set => reference = value;
		}
	}
}
