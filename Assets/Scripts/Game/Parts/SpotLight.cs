using System;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class SpotLight : BasePart
	{
		public override void Awake()
		{
			base.Awake();
			m_leftAttachment = transform.Find("LeftAttachment").gameObject;
			m_rightAttachment = transform.Find("RightAttachment").gameObject;
			m_topAttachment = transform.Find("TopAttachment").gameObject;
			m_bottomAttachment = transform.Find("BottomAttachment").gameObject;
			m_bottomLeftAttachment = transform.Find("BottomLeftAttachment").gameObject;
			m_bottomRightAttachment = transform.Find("BottomRightAttachment").gameObject;
			m_topLeftAttachment = transform.Find("TopLeftAttachment").gameObject;
			m_topRightAttachment = transform.Find("TopRightAttachment").gameObject;
			m_leftAttachment.SetActive(false);
			m_rightAttachment.SetActive(false);
			m_topAttachment.SetActive(false);
			m_bottomAttachment.SetActive(false);
			m_bottomLeftAttachment.SetActive(false);
			m_bottomRightAttachment.SetActive(false);
			m_topLeftAttachment.SetActive(false);
			m_topRightAttachment.SetActive(false);
			lightSource = GetComponentInChildren<PointLightSource>();
			if (m_lightConeContainer != null)
			{
				m_lightConeContainer.transform.localScale = Vector3.one * m_lightConeTargetScale;
			}
		}

		public override BasePart.GridRotation AutoAlignRotation(BasePart.JointConnectionDirection target)
		{
			switch (target)
			{
				case BasePart.JointConnectionDirection.Right:
					return BasePart.GridRotation.Deg_90;
				case BasePart.JointConnectionDirection.Up:
					return BasePart.GridRotation.Deg_180;
				case BasePart.JointConnectionDirection.Left:
					return BasePart.GridRotation.Deg_270;
				case BasePart.JointConnectionDirection.Down:
					return BasePart.GridRotation.Deg_0;
				default:
					return BasePart.GridRotation.Deg_0;
			}
		}

		public override void ChangeVisualConnections()
		{
			bool canConnectUp = contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Up, m_gridRotation));
			bool canConnectDown = contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Down, m_gridRotation));
			bool canConnectLeft = contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Left, m_gridRotation));
			bool canConnectRight = contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Right, m_gridRotation));
			bool canConnectUpLeft = contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.UpLeft, m_gridRotation));
			bool canConnectDownLeft = contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.DownLeft, m_gridRotation));
			bool canConnectUpRight = contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.UpRight, m_gridRotation));
			bool canConnectDownRight = contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.DownRight, m_gridRotation));
			bool diagonalRotation = m_gridRotation == BasePart.GridRotation.Deg_135 || m_gridRotation == BasePart.GridRotation.Deg_45 || m_gridRotation == BasePart.GridRotation.Deg_225 || m_gridRotation == BasePart.GridRotation.Deg_315;
			m_leftAttachment.SetActive(canConnectLeft && !diagonalRotation);
			m_rightAttachment.SetActive(canConnectRight && !diagonalRotation);
			m_topAttachment.SetActive(canConnectUp && !diagonalRotation);
			m_bottomAttachment.SetActive((canConnectDown && !diagonalRotation) || (!canConnectUp && !canConnectLeft && !canConnectRight && !diagonalRotation));
			m_bottomLeftAttachment.SetActive(canConnectDownLeft && diagonalRotation);
			m_bottomRightAttachment.SetActive(canConnectDownRight && diagonalRotation);
			m_topLeftAttachment.SetActive(canConnectUpLeft && diagonalRotation);
			m_topRightAttachment.SetActive(canConnectUpRight && diagonalRotation);
			if (!canConnectUp && !canConnectDownLeft && !canConnectLeft && !canConnectRight && !canConnectUpLeft && !canConnectDownLeft && !canConnectUpRight && !canConnectDownRight)
			{
				m_bottomAttachment.SetActive(true);
			}
		}

		private void FixedUpdate()
		{
			if (!contraption)
			{
				return;
			}
			if (m_lightConeContainer != null)
			{
				m_lightConeContainer.transform.localScale = Vector3.Lerp(m_lightConeContainer.transform.localScale, Vector3.forward + Vector3.up + Vector3.right * m_lightConeTargetScale, Time.deltaTime * 30f);
			}
		}

		public override bool CanBeEnabled()
		{
			return true;
		}

		public override bool HasOnOffToggle()
		{
			return true;
		}

		public override bool IsEnabled()
		{
			return activated;
		}

		public override bool IsIntegralPart()
		{
			return false;
		}

		public override bool IsPowered()
		{
			return false;
		}

		public override bool CanBeEnclosed()
		{
			return false;
		}

		public override void OnDetach()
		{
			base.OnDetach();
		}

		protected override void OnTouch()
		{
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.toggleLamp, transform.position);
			SetEnabled(!activated);
		}

		public override void SetEnabled(bool enabled)
		{
			activated = enabled;
			lightSource.isEnabled = activated;
			contraption.UpdateEngineStates(ConnectedComponent);
			m_lightConeTargetScale = ((!activated) ? 0.001f : 3f);
		}

		private bool activated;

		private GameObject m_leftAttachment;

		private GameObject m_rightAttachment;

		private GameObject m_topAttachment;

		private GameObject m_bottomAttachment;

		private GameObject m_bottomLeftAttachment;

		private GameObject m_bottomRightAttachment;

		private GameObject m_topLeftAttachment;

		private GameObject m_topRightAttachment;

		private PointLightSource lightSource;

		[SerializeField]
		private GameObject m_lightConeContainer;

		private float m_lightConeTargetScale;
	}
}
