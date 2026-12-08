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

		// Level data sets it on Bridge, PositionSerializer and CameraExportAction
		// records, and ObjectDeserializer looks it up on those derived types, so it
		// is protected: GetField does not return a base class's private fields.
		[FormerlySerializedAs("forceEnd")]
		[LevelDataName("forceEnd")]
		[SerializeField]
		protected bool m_forceEnd;
	}
}
