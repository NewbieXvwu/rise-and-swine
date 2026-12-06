using UnityEngine;

namespace RiseAndSwine.Cameras
{
	public class CameraExportAction : ExportAction
	{
		public override void StartActions()
		{
			CameraPreview preview = GetComponent<CameraPreview>();
			if (!preview || preview.ControlPoints == null || preview.ControlPoints.Count == 0)
			{
				return;
			}
			Vector2 startPosition = preview.ControlPoints[0].position;
			transform.position = new Vector3(startPosition.x, startPosition.y, transform.position.z);
		}

		public override void EndActions()
		{
		}
	}
}
