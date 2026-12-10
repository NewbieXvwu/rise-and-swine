using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class Slingshot : WPFMonoBehaviour
	{
		private const float BandWidth = 0.25f;

		// Where the front and back rubber bands are tied to the frame, and where the
		// pad starts before the first SetDrawPosition.
		private const float FrontBandX = 0.47f;

		private const float FrontBandY = 2.23f;

		private const float FrontBandZ = -0.012f;

		private const float BackBandX = -0.57f;

		private const float BackBandY = 2.2f;

		private const float BackBandZ = -0.38f;

		private const float InitialPadX = -3f;

		private const float InitialPadY = -1f;

		// A free pad snaps back by RecoilPerFrame per 60 Hz frame until its squared
		// draw is below RestSquaredDraw.
		private const float RestSquaredDraw = 0.0001f;

		private const float RecoilPerFrame = 0.95f;

		private const float ReferenceFrameSeconds = 0.01666667f;

		private const float RadiansToDegrees = 57.29578f;

		// A barely drawn free pad turns back towards upright by up to this many degrees.
		private const float MaxPadTurn = 180f;

		private void Awake()
		{
			m_pad = transform.Find("Pad").gameObject;
			m_restPosition = m_pad.transform.localPosition;
			GameObject line1Object = new GameObject("Line1");
			line1Object.transform.parent = transform;
			line1Object.transform.localPosition = Vector3.zero;
			GameObject line2Object = new GameObject("Line2");
			line2Object.transform.parent = transform;
			line2Object.transform.localPosition = Vector3.zero;
			m_line1 = line1Object.AddComponent<LineRenderer>();
			m_line1.useWorldSpace = false;
			m_line1.startWidth = BandWidth;
			m_line1.endWidth = BandWidth;
			m_line1.sharedMaterial = m_rubberBandMaterial;
			m_line1.positionCount = 2;
			m_line1.SetPosition(0, new Vector3(FrontBandX, FrontBandY, FrontBandZ));
			m_line1.SetPosition(1, new Vector3(InitialPadX, InitialPadY, FrontBandZ));
			m_line2 = line2Object.AddComponent<LineRenderer>();
			m_line2.useWorldSpace = false;
			m_line2.startWidth = BandWidth;
			m_line2.endWidth = BandWidth;
			m_line2.sharedMaterial = m_rubberBandMaterial;
			m_line2.positionCount = 2;
			m_line2.SetPosition(0, new Vector3(BackBandX, BackBandY, BackBandZ));
			m_line2.SetPosition(1, new Vector3(InitialPadX, InitialPadY, BackBandZ));
			SetDrawPosition(Vector3.zero);
		}

		private void Update()
		{
			if (m_state == Slingshot.State.Free && m_drawPosition.sqrMagnitude > RestSquaredDraw)
			{
				// Frame-rate independent version of "*= 0.95 per 60 Hz frame"; the old
				// per-frame factor snapped back 2-4x faster on 120-240 Hz displays.
				m_drawPosition *= FloatMath.Pow(RecoilPerFrame, Time.deltaTime / ReferenceFrameSeconds);
				SetDrawPosition(m_drawPosition);
			}
		}

		public void SetDrawPosition(Vector3 drawPosition)
		{
			m_drawPosition = drawPosition;
			Vector3 padLocalPosition = drawPosition + m_restPosition;
			padLocalPosition.z = m_restPosition.z;
			m_line1.SetPosition(1, new Vector3(padLocalPosition.x, padLocalPosition.y, FrontBandZ));
			m_line2.SetPosition(1, new Vector3(padLocalPosition.x, padLocalPosition.y, BackBandZ));
			m_pad.transform.localPosition = padLocalPosition;
			Vector3 pullDirection = -drawPosition.normalized;
			float angleDegrees = RadiansToDegrees * FloatMath.Atan2(pullDirection.y, pullDirection.x);
			Quaternion padRotation = Quaternion.AngleAxis(angleDegrees, Vector3.forward);
			if (m_state == Slingshot.State.Free)
			{
				float pullAmount = 2f * drawPosition.sqrMagnitude;
				if (pullAmount < 1f)
				{
					padRotation = Quaternion.RotateTowards(padRotation, Quaternion.AngleAxis(0f, Vector3.forward), MaxPadTurn * (1f - pullAmount));
				}
			}
			m_pad.transform.rotation = padRotation;
		}

		public bool IsFree()
		{
			return m_state == Slingshot.State.Free;
		}

		public void StartShot()
		{
			m_state = Slingshot.State.InUse;
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.slingshotStretched);
		}

		public void EndShot()
		{
			m_state = Slingshot.State.Free;
		}

		[SerializeField]
		private Material m_rubberBandMaterial;

		private State m_state;

		private LineRenderer m_line1;

		private LineRenderer m_line2;

		private GameObject m_pad;

		private Vector3 m_restPosition;

		private Vector3 m_drawPosition;

		private enum State
		{
			Free,
			InUse
		}
	}
}
