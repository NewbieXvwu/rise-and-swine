using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>Editor gizmo helpers for level objects.</summary>
	public class GizmoUtils : MonoBehaviour
	{
		public static void DrawArrow(Vector3 pos, Vector3 direction)
		{
			if (direction.magnitude != 0f)
			{
				float d = 0.35f;
				float arrowAngle = 30f;
				Vector3 a = Quaternion.AngleAxis(arrowAngle + 180f, Vector3.forward) * direction;
				Vector3 a2 = Quaternion.AngleAxis(-arrowAngle - 180f, Vector3.forward) * direction;
				Gizmos.DrawRay(pos, direction);
				Gizmos.DrawRay(pos + direction, a * d);
				Gizmos.DrawRay(pos + direction, a2 * d);
			}
		}
	}
}
