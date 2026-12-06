using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class Levitation : WPFMonoBehaviour
	{
		private void Awake()
		{
			tf = transform;
			original = tf.localPosition;
			max = 6.28318548f;
		}

		private void Update()
		{
			t += Time.unscaledDeltaTime * speed;
			t %= max;
			tf.localPosition = original + new Vector3(0f, RiseAndSwine.Core.FloatMath.Sin(t) * magnitude);
		}

		[SerializeField]
		private float magnitude;

		[SerializeField]
		private float speed = 1f;

		private Vector3 original;

		private Transform tf;

		private float t;

		private float max;
	}
}
