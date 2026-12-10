using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class DessertPlace : MonoBehaviour
	{
		// Editor gizmo colours: yellow for a flying dessert, orange for one on
		// the ground. The green channel above 1 is the original value; Unity
		// clamps it when drawing.
		private const float FlyingGizmoGreen = 1.05f;

		private const float GroundGizmoBlue = 0.15f;

		// Both gizmos are drawn semi-transparent.
		private const float GizmoAlpha = 0.6f;

		private void OnDrawGizmos()
		{
			Gizmos.matrix = transform.localToWorldMatrix;
			if (isFlying)
			{
				Gizmos.color = new Color(1f, FlyingGizmoGreen, 0f, GizmoAlpha);
			}
			else
			{
				Gizmos.color = new Color(1f, 0.5f, GroundGizmoBlue, GizmoAlpha);
			}
			Gizmos.DrawCube(Vector3.up * 0.5f, Vector3.one);
		}

		public bool isFlying;
	}
}
