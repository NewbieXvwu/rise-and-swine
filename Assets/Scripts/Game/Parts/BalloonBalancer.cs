using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>Keeps a part with balloons upright with a configurable joint whose spring grows with the number of balloons.</summary>
	public class BalloonBalancer : MonoBehaviour
	{
		private void Update()
		{
			if (m_joint)
			{
				m_joint.connectedAnchor = transform.position;
			}
		}

		public void AddBalloon()
		{
			m_balloonCount++;
			if (!m_joint)
			{
				ConfigurableJoint configurableJoint = gameObject.AddJoint<ConfigurableJoint>();
				configurableJoint.configuredInWorldSpace = false;
				configurableJoint.autoConfigureConnectedAnchor = false;
				configurableJoint.anchor = Vector3.zero;
				configurableJoint.axis = Vector3.forward;
				configurableJoint.angularXMotion = ConfigurableJointMotion.Limited;
				configurableJoint.angularYMotion = ConfigurableJointMotion.Locked;
				configurableJoint.angularZMotion = ConfigurableJointMotion.Locked;
				SoftJointLimit lowAngularXLimit = configurableJoint.lowAngularXLimit;
				const float lowerTiltLimitDegrees = -1f;
				lowAngularXLimit.limit = lowerTiltLimitDegrees;
				configurableJoint.lowAngularXLimit = lowAngularXLimit;
				SoftJointLimitSpring angularXLimitSpring = configurableJoint.angularXLimitSpring;
				const float initialBalanceStiffness = 100f;
				angularXLimitSpring.spring = initialBalanceStiffness;
				configurableJoint.angularXLimitSpring = angularXLimitSpring;
				configurableJoint.enablePreprocessing = false;
				m_joint = configurableJoint;
			}
		}

		public void RemoveBalloon()
		{
			m_balloonCount--;
			if (m_joint && m_balloonCount == 0)
			{
				Destroy(m_joint);
				m_joint = null;
			}
		}

		public void Configure(float powerFactor)
		{
			if (m_joint)
			{
				SoftJointLimitSpring angularXLimitSpring = m_joint.angularXLimitSpring;
				const float balanceStiffnessPerBalloon = 20f;
				angularXLimitSpring.spring = (float)m_balloonCount * balanceStiffnessPerBalloon * powerFactor;
				m_joint.angularXLimitSpring = angularXLimitSpring;
			}
		}

		private int m_balloonCount;

		[SerializeField]
		private ConfigurableJoint m_joint;
	}
}
