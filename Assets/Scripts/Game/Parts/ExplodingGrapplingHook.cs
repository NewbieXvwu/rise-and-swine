using System;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>The alien grappling hook: a touch fires its projectile (ExplodingGrapplingHookProjectile).</summary>
	public class ExplodingGrapplingHook : BasePart
	{
		// The projectile sits just in front of the launcher.
		private const float ProjectileDepth = 0.1f;

		public override bool CanBeEnabled()
		{
			return true;
		}

		public override bool CanBeEnclosed()
		{
			return false;
		}

		public override bool IsEnabled()
		{
			return m_enabled;
		}

		public override BasePart.Direction EffectDirection()
		{
			return BasePart.RotateWithEightDirections(BasePart.Direction.Right, m_gridRotation);
		}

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
			m_eightWay = true;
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

		protected override void OnTouch()
		{
			if (!m_enabled && CanBeEnabled())
			{
				Shoot();
			}
		}

		private void Shoot()
		{
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.alienLaserFire, transform);
			m_enabled = true;
			m_currentProjectile = Instantiate<GameObject>(m_projectilePrefab).GetComponent<ExplodingGrapplingHookProjectile>();
			m_particleEffect.Play();
			m_currentProjectile.transform.parent = transform;
			m_currentProjectile.transform.localPosition = Vector3.forward * ProjectileDepth;
			m_currentProjectile.transform.rotation = transform.rotation;
			Physics.IgnoreCollision(m_currentProjectile.GetComponentInChildren<Collider>(), gameObject.GetComponentInChildren<Collider>());
			ExplodingGrapplingHookProjectile projectile = m_currentProjectile;
			projectile.OnExplosion += new Action(delegate ()
			{
				m_enabled = false;
			});
		}

		[SerializeField]
		private GameObject m_projectilePrefab;

		[SerializeField]
		private ParticleSystem m_particleEffect;

		private bool m_enabled;

		private GameObject m_leftAttachment;

		private GameObject m_rightAttachment;

		private GameObject m_topAttachment;

		private GameObject m_bottomAttachment;

		private GameObject m_bottomLeftAttachment;

		private GameObject m_bottomRightAttachment;

		private GameObject m_topLeftAttachment;

		private GameObject m_topRightAttachment;

		private ExplodingGrapplingHookProjectile m_currentProjectile;
	}
}
