using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Cameras
{
	public class ExportAction : WPFMonoBehaviour
	{
		public virtual void StartActions()
		{
		}

		public virtual void EndActions()
		{
		}

		// The baked levels override it on Bridge, PositionSerializer and
		// CameraExportAction records. It was protected because the binary level
		// reader looked it up on those derived types by name.
		[FormerlySerializedAs("forceEnd")]
		[SerializeField]
		protected bool m_forceEnd;
	}
}
