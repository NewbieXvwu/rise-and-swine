using System;
using System.Collections.Generic;
using UnityEngine;

public class Kicker : BasePart
{
	public override BasePart.Direction EffectDirection()
	{
		return BasePart.Rotate(BasePart.Direction.Right, m_gridRotation);
	}

	public override void SetRotation(BasePart.GridRotation rotation)
	{
		m_gridRotation = rotation;
		SetColorMark();
	}

	private void SetColorMark()
	{
		int markIndex = m_colorMarks.Length;
		while (--markIndex >= 0)
		{
			if (m_colorMarks[markIndex])
			{
				m_colorMarks[markIndex].GetComponent<Renderer>().enabled = false;
			}
		}
		if (m_colorMarks[(int)m_gridRotation])
		{
			m_colorMarks[(int)m_gridRotation].GetComponent<Renderer>().enabled = true;
		}
	}

	public override void Awake()
	{
		base.Awake();
		m_colorMarks[0] = transform.Find("Deg0").gameObject;
		m_colorMarks[1] = transform.Find("Deg90").gameObject;
		m_colorMarks[2] = transform.Find("Deg180").gameObject;
		m_colorMarks[3] = transform.Find("Deg270").gameObject;
		SetColorMark();
	}

	public override void Initialize()
	{
		if (WPFMonoBehaviour.levelManager.ContraptionRunning == null)
		{
			return;
		}
		m_JointsToBreak = WPFMonoBehaviour.levelManager.ContraptionRunning.FindPartFixedJoints(this);
		contraption.ChangeOneShotPartAmount(m_partType, EffectDirection(), 1);
	}

	protected override void OnTouch()
	{
		if (!m_isTriggered)
		{
			m_isTriggered = true;
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.kickerDetach, transform.position);
			contraption.ChangeOneShotPartAmount(m_partType, EffectDirection(), -1);
			for (int jointIndex = 0; jointIndex < m_JointsToBreak.Count; jointIndex++)
			{
				if (m_JointsToBreak[jointIndex])
				{
					Destroy(m_JointsToBreak[jointIndex]);
					BasePart jointPart = m_JointsToBreak[jointIndex].gameObject.GetComponent<BasePart>();
					if (jointPart)
					{
						jointPart.HandleJointBreak(1000f, false);
					}
				}
				m_JointsToBreak[jointIndex] = null;
			}
			m_JointsToBreak.Clear();
		}
	}

	private bool m_isTriggered;

	private List<Joint> m_JointsToBreak;

	private GameObject[] m_colorMarks = new GameObject[8];
}
