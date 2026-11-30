using System;
using UnityEngine;

public class ExplodingGrapplingHook : BasePart
{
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
		m_leftAttachment = base.transform.Find("LeftAttachment").gameObject;
		m_rightAttachment = base.transform.Find("RightAttachment").gameObject;
		m_topAttachment = base.transform.Find("TopAttachment").gameObject;
		m_bottomAttachment = base.transform.Find("BottomAttachment").gameObject;
		m_bottomLeftAttachment = base.transform.Find("BottomLeftAttachment").gameObject;
		m_bottomRightAttachment = base.transform.Find("BottomRightAttachment").gameObject;
		m_topLeftAttachment = base.transform.Find("TopLeftAttachment").gameObject;
		m_topRightAttachment = base.transform.Find("TopRightAttachment").gameObject;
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
		bool flag = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Up, m_gridRotation));
		bool flag2 = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Down, m_gridRotation));
		bool flag3 = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Left, m_gridRotation));
		bool flag4 = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Right, m_gridRotation));
		bool flag5 = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.UpLeft, m_gridRotation));
		bool flag6 = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.DownLeft, m_gridRotation));
		bool flag7 = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.UpRight, m_gridRotation));
		bool flag8 = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.DownRight, m_gridRotation));
		bool flag9 = m_gridRotation == BasePart.GridRotation.Deg_135 || m_gridRotation == BasePart.GridRotation.Deg_45 || m_gridRotation == BasePart.GridRotation.Deg_225 || m_gridRotation == BasePart.GridRotation.Deg_315;
		m_leftAttachment.SetActive(flag3 && !flag9);
		m_rightAttachment.SetActive(flag4 && !flag9);
		m_topAttachment.SetActive(flag && !flag9);
		m_bottomAttachment.SetActive((flag2 && !flag9) || (!flag && !flag3 && !flag4 && !flag9));
		m_bottomLeftAttachment.SetActive(flag6 && flag9);
		m_bottomRightAttachment.SetActive(flag8 && flag9);
		m_topLeftAttachment.SetActive(flag5 && flag9);
		m_topRightAttachment.SetActive(flag7 && flag9);
		if (!flag && !flag6 && !flag3 && !flag4 && !flag5 && !flag6 && !flag7 && !flag8)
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
		Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.alienLaserFire, base.transform);
		m_enabled = true;
		currentProjectile = UnityEngine.Object.Instantiate<GameObject>(m_projectilePrefab).GetComponent<ExplodingGrapplingHookProjectile>();
		m_particleEffect.Play();
		currentProjectile.transform.parent = base.transform;
		currentProjectile.transform.localPosition = Vector3.forward * 0.1f;
		currentProjectile.transform.rotation = base.transform.rotation;
		Physics.IgnoreCollision(currentProjectile.GetComponentInChildren<Collider>(), base.gameObject.GetComponentInChildren<Collider>());
		ExplodingGrapplingHookProjectile explodingGrapplingHookProjectile = currentProjectile;
		explodingGrapplingHookProjectile.OnExplosion = (Action)Delegate.Combine(explodingGrapplingHookProjectile.OnExplosion, new Action(delegate ()
		{
			m_enabled = false;
		}));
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

	private ExplodingGrapplingHookProjectile currentProjectile;
}
