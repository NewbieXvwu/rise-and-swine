using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>Draws a rope between two anchors with a LineRenderer.</summary>
	public class RopeVisualization : MonoBehaviour
	{
		private const float LineWidth = 0.05f;

		private void Awake()
		{
			lr = gameObject.AddComponent<LineRenderer>();
		}

		public void Start()
		{
			lr.material = m_stringMaterial;
			lr.positionCount = 2;
			lr.startWidth = LineWidth;
			lr.endWidth = LineWidth;
			lr.startColor = Color.black;
			lr.endColor = Color.black;
		}

		private void OnDisable()
		{
			if (lr)
			{
				lr.enabled = false;
			}
		}

		private void OnEnable()
		{
			if (lr)
			{
				lr.enabled = true;
			}
		}

		private void OnDestroy()
		{
			Destroy(lr);
		}

		public void LateUpdate()
		{
			Vector3 position = transform.TransformPoint(m_pos1Anchor);
			Vector3 position2 = m_pos2Transform.TransformPoint(m_pos2Anchor);
			lr.SetPosition(0, position);
			lr.SetPosition(1, position2);
		}

		public Material m_stringMaterial;

		public Vector3 m_pos1Anchor;

		public Vector3 m_pos2Anchor;

		public Transform m_pos2Transform;

		private LineRenderer lr;
	}
}
