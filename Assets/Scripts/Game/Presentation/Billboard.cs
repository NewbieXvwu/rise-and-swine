using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class Billboard : MonoBehaviour
	{
		public void LateUpdate()
		{
			Vector3 normalized = (transform.position - Camera.main.transform.position).normalized;
			Vector3 rhs = transform.right;
			if (m_upFrom)
			{
				rhs = Vector3.Cross(m_upFrom.up, normalized);
			}
			Vector3 normalized2 = Vector3.Cross(normalized, rhs).normalized;
			transform.rotation = Quaternion.LookRotation(normalized, normalized2);
		}

		[SerializeField]
		private Transform m_upFrom;
	}
}
