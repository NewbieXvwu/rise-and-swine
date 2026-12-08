using RiseAndSwine.Core;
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

		[FormerlySerializedAs("forceEnd")]
		[LevelDataName("forceEnd")]
		public bool m_forceEnd;
	}
}
