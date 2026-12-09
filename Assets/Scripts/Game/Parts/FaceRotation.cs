using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Parts
{
	public class FaceRotation : MonoBehaviour
	{
		// When the face follows the mouse, the offset from the face to the pointer is
		// scaled by this, so the face reaches its full turn about 3.3 units away.
		private const float MouseFollowScale = 0.3f;

		// Default for how far the face features move at full turn.
		private const float DefaultMaxMove = 0.2f;

		// Default depth of the rotation pivot behind the face features (used negated).
		private const float DefaultPivotDepth = 0.5f;

		public void SetTargetDirection(Vector3 direction)
		{
			if (!m_followMouse)
			{
				m_targetDirectionSet = true;
				m_targetDirection = direction;
			}
		}

		public void ScaleFaceZ(float scale)
		{
			foreach (TargetInfo targetInfo in m_targets)
			{
				if (targetInfo != null)
				{
					TargetInfo targetInfo2 = targetInfo;
					targetInfo2.TargetPosition.z = targetInfo2.TargetPosition.z * scale;
				}
			}
		}

		private void Start()
		{
			if (!m_positionsSet)
			{
				m_positionsSet = true;
				foreach (TargetInfo targetInfo in m_targets)
				{
					if (targetInfo != null)
					{
						targetInfo.TargetPosition = targetInfo.TargetObject.transform.localPosition;
					}
				}
			}
			m_targetDirectionSet = false;
		}

		private void Update()
		{
			if (m_followMouse)
			{
				Camera camera = GuiManager.MainOrHudCamera();
				if (camera == null)
				{
					return;
				}
				Vector3 a = camera.ScreenToWorldPoint(InputManager.MousePosition);
				Vector3 a2 = a - transform.position;
				a2.z = 0f;
				m_normalizedDirection = MouseFollowScale * a2;
			}
			if (m_targetDirectionSet)
			{
				m_normalizedDirection = m_targetDirection;
			}
			m_normalizedDirection = Quaternion.Inverse(transform.rotation) * m_normalizedDirection;
			if (m_normalizedDirection.sqrMagnitude > 1f)
			{
				m_normalizedDirection.Normalize();
			}
			Vector3 vector = m_maxMove * m_normalizedDirection;
			Vector3 rotationAxis = new Vector3(vector.x, vector.y, m_zOffset);
			Vector3 normalized = rotationAxis.normalized;
			Quaternion rotation = Quaternion.FromToRotation(new Vector3(0f, 0f, m_zOffset), normalized);
			for (int i = 0; i < m_targets.Count; i++)
			{
				RotateTarget(m_targets[i], rotation);
			}
		}

		private void RotateTarget(TargetInfo info, Quaternion rotation)
		{
			if (info == null)
			{
				return;
			}
			Vector3 targetPosition = info.TargetPosition;
			targetPosition.z = info.ZOffset;
			Vector3 vector = rotation * targetPosition;
			Quaternion rotation2 = Quaternion.FromToRotation(targetPosition, vector);
			Vector3 rotatedRight = rotation2 * Vector3.right;
			Vector3 rotatedUp = rotation2 * Vector3.up;
			Vector3 one = Vector3.one;
			if (info.IgnoreX)
			{
				vector.x = info.TargetPosition.x;
			}
			else
			{
				one.x = rotatedRight.x;
			}
			if (info.IgnoreY)
			{
				vector.y = info.TargetPosition.y;
			}
			else
			{
				one.y = rotatedUp.y;
			}
			vector.z = info.TargetPosition.z;
			info.TargetObject.transform.localPosition = vector;
			info.TargetObject.transform.localScale = new Vector3(info.ScaleFactor.x * one.x + (1f - info.ScaleFactor.x), info.ScaleFactor.y * one.y + (1f - info.ScaleFactor.y), 1f);
		}

		[SerializeField]
		private bool m_followMouse;

		[SerializeField]
		private float m_maxMove = DefaultMaxMove;

		[SerializeField]
		private float m_zOffset = -DefaultPivotDepth;

		[SerializeField]
		private List<TargetInfo> m_targets;

		private Vector3 m_normalizedDirection;

		private Vector3 m_targetDirection;

		private bool m_targetDirectionSet;

		private Vector3 m_target2Position;

		[SerializeField]
		[HideInInspector]
		private bool m_positionsSet;

		[Serializable]
		public class TargetInfo
		{
			[FormerlySerializedAs("ignoreX")]
			public bool IgnoreX;

			[FormerlySerializedAs("ignoreY")]
			public bool IgnoreY;

			[FormerlySerializedAs("m_target")]
			public GameObject TargetObject;

			[FormerlySerializedAs("m_zOffset")]
			public float ZOffset = 1f;

			[FormerlySerializedAs("m_scaleFactor")]
			public Vector2 ScaleFactor = new Vector2(1f, 1f);

			[FormerlySerializedAs("m_targetPosition")]
			[HideInInspector]
			public Vector3 TargetPosition;
		}
	}
}
