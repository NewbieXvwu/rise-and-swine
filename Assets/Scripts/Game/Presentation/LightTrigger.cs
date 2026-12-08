using RiseAndSwine.Messages;
using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class LightTrigger : MonoBehaviour, ILightReceiver
	{
		public PointLightSource LightSource
		{
			get
			{
				return m_lightSource;
			}
		}

		public void Init(PointLightSource pls)
		{
			this.m_lightSource = pls;
		}

		private void Start()
		{
			m_cachedTransform = transform;
		}

		private void Update()
		{
			m_cachedTransform.position += Vector3.zero;
		}

		private void OnTriggerEnter(Collider c)
		{
			if (m_lightSource == null)
			{
				return;
			}
			if (m_lightSource.m_lightType == PointLightMask.LightType.PointLight && m_lightSource.m_canLightObjects && m_lightSource.IsEnabled)
			{
				MessageDispatch.SendUpwards<ILightReceiver>(c, r => r.Lit());
			}
		}

		private void OnTriggerStay(Collider c)
		{
			if (m_lightSource == null)
			{
				return;
			}
			if (m_lightSource.m_lightType == PointLightMask.LightType.PointLight && m_lightSource.m_canLightObjects && m_lightSource.IsEnabled)
			{
				MessageDispatch.Send<ILightReceiver>(c, r => r.Lit());
			}
			else if (m_lightSource.m_lightType == PointLightMask.LightType.BeamLight && m_lightSource.m_canLightObjects && m_lightSource.IsEnabled)
			{
				float beamAngle = m_lightSource.m_beamAngle;
				Vector3 a = Vector3.up * c.transform.position.y + Vector3.right * c.transform.position.x;
				Vector3 b = Vector3.up * transform.position.y + Vector3.right * transform.position.x;
				Vector3 from = a - b;
				float num = Vector3.Angle(from, m_lightSource.transform.up);
				float num2 = Vector3.Distance(a, b);
				if (num2 <= m_lightSource.m_baseLightSize + m_lightSource.m_borderWidth || num < beamAngle * 0.5f)
				{
					MessageDispatch.SendUpwards<ILightReceiver>(c, r => r.Lit());
				}
			}
		}

		public void Lit()
		{
			if (m_lightSource != null && !m_lightSource.IsEnabled && m_lightSource.m_canBeLit)
			{
				m_lightSource.IsEnabled = true;
			}
		}

		private PointLightSource m_lightSource;

		private Transform m_cachedTransform;
	}
}
