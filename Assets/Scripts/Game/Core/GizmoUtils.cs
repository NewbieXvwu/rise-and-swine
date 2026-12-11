using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>Editor gizmo helpers for level objects.</summary>
	public class GizmoUtils : MonoBehaviour
	{
		// The arrow's head is this long and its barbs sit this far from the
		// direction, on the opposite side.
		private const float ArrowLength = 0.35f;
		private const float ArrowAngle = 30f;
		private const float OppositeAngle = 180f;

		public static void DrawArrow(Vector3 pos, Vector3 direction)
		{
			if (direction.magnitude != 0f)
			{
				float d = ArrowLength;
				float arrowAngle = ArrowAngle;
				Vector3 a = Quaternion.AngleAxis(arrowAngle + OppositeAngle, Vector3.forward) * direction;
				Vector3 a2 = Quaternion.AngleAxis(-arrowAngle - OppositeAngle, Vector3.forward) * direction;
				Gizmos.DrawRay(pos, direction);
				Gizmos.DrawRay(pos + direction, a * d);
				Gizmos.DrawRay(pos + direction, a2 * d);
			}
		}
	}
}
