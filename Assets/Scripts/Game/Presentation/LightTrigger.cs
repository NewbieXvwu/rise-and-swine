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
				return pls;
			}
		}

		public void Init(PointLightSource pls)
		{
			this.pls = pls;
		}

		private void Start()
		{
			cachedTransform = transform;
		}

		private void Update()
		{
			cachedTransform.position += Vector3.zero;
		}

		private void OnTriggerEnter(Collider c)
		{
			if (pls == null)
			{
				return;
			}
			if (pls.lightType == PointLightMask.LightType.PointLight && pls.canLitObjects && pls.isEnabled)
			{
				MessageDispatch.SendUpwards<ILightReceiver>(c, r => r.Lit());
			}
		}

		private void OnTriggerStay(Collider c)
		{
			if (pls == null)
			{
				return;
			}
			if (pls.lightType == PointLightMask.LightType.PointLight && pls.canLitObjects && pls.isEnabled)
			{
				MessageDispatch.Send<ILightReceiver>(c, r => r.Lit());
			}
			else if (pls.lightType == PointLightMask.LightType.BeamLight && pls.canLitObjects && pls.isEnabled)
			{
				float beamAngle = pls.beamAngle;
				Vector3 a = Vector3.up * c.transform.position.y + Vector3.right * c.transform.position.x;
				Vector3 b = Vector3.up * transform.position.y + Vector3.right * transform.position.x;
				Vector3 from = a - b;
				float angle = Vector3.Angle(from, pls.transform.up);
				float distance = Vector3.Distance(a, b);
				if (distance <= pls.baseLightSize + pls.borderWidth || angle < beamAngle * 0.5f)
				{
					MessageDispatch.SendUpwards<ILightReceiver>(c, r => r.Lit());
				}
			}
		}

		public void Lit()
		{
			if (pls != null && !pls.isEnabled && pls.canBeLit)
			{
				pls.isEnabled = true;
			}
		}

		private PointLightSource pls;

		private Transform cachedTransform;
	}
}
