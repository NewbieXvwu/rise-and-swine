using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Ui
{
	public class SliderButton : MonoBehaviour
	{
		// A placed button turns half a turn away from its side and shrinks to this
		// scale before it slides in.
		private const float HalfTurn = 180f;

		private const float HiddenScale = 0.1f;

		protected virtual void Start()
		{
			SetInitialValues();
		}

		public void SetInitialValues()
		{
			int placedCount = 0;
			foreach (string buttonName in m_buttonOrder)
			{
				Transform buttonTransform = base.transform.FindChildRecursively(buttonName);
				if (!(buttonTransform == null) && (!(buttonTransform.GetComponent<Collider>() != null) || buttonTransform.GetComponent<Collider>().enabled))
				{
					if (m_originalButtonTransforms.ContainsKey(buttonName))
					{
						buttonTransform.localPosition = m_originalButtonTransforms[buttonName].position;
						buttonTransform.localRotation = m_originalButtonTransforms[buttonName].rotation;
						buttonTransform.localScale = m_originalButtonTransforms[buttonName].scale;
					}
					else
					{
						OriginalTransform originalTransform;
						originalTransform.position = buttonTransform.localPosition;
						originalTransform.rotation = buttonTransform.localRotation;
						originalTransform.scale = buttonTransform.localScale;
						m_originalButtonTransforms.Add(buttonName, originalTransform);
					}
					float xSign = Mathf.Sign(buttonTransform.transform.position.x);
					buttonTransform.transform.localRotation *= Quaternion.AngleAxis(xSign * -HalfTurn, Vector3.back);
					buttonTransform.transform.localScale = Vector3.one * HiddenScale;
					placedCount++;
				}
			}
		}

		[FormerlySerializedAs("ButtonOrder")]
		[SerializeField]
		private List<string> m_buttonOrder = new List<string>();

		private Dictionary<string, OriginalTransform> m_originalButtonTransforms = new Dictionary<string, OriginalTransform>();

		private struct OriginalTransform
		{
			public Vector3 position;

			public Quaternion rotation;

			public Vector3 scale;
		}
	}
}
