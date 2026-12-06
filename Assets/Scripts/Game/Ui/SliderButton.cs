using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Ui
{
	public class SliderButton : MonoBehaviour
	{
		protected virtual void Start()
		{
			SetInitialValues();
		}

		public void SetInitialValues()
		{
			int num = 0;
			foreach (string text in m_buttonOrder)
			{
				Transform transform = base.transform.FindChildRecursively(text);
				if (!(transform == null) && (!(transform.GetComponent<Collider>() != null) || transform.GetComponent<Collider>().enabled))
				{
					if (m_originalButtonTransforms.ContainsKey(text))
					{
						transform.localPosition = m_originalButtonTransforms[text].position;
						transform.localRotation = m_originalButtonTransforms[text].rotation;
						transform.localScale = m_originalButtonTransforms[text].scale;
					}
					else
					{
						OriginalTransform value;
						value.position = transform.localPosition;
						value.rotation = transform.localRotation;
						value.scale = transform.localScale;
						m_originalButtonTransforms.Add(text, value);
					}
					float num2 = Mathf.Sign(transform.transform.position.x);
					transform.transform.localRotation *= Quaternion.AngleAxis(num2 * -180f, Vector3.back);
					transform.transform.localScale = Vector3.one * 0.1f;
					num++;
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
