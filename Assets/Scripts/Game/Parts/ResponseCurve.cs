using System.Collections.Generic;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>A piecewise linear curve through the points added to it, in the order added. Wings and tails use it for their lift.</summary>
	public class ResponseCurve
	{
		public void AddPoint(float x, float value)
		{
			data.Add(new DataPoint(x, value));
		}

		public float Get(float x)
		{
			if (data.Count < 2)
			{
				return 0f;
			}
			DataPoint dataPoint = data[0];
			DataPoint dataPoint2 = data[data.Count - 1];
			if (x < dataPoint.x)
			{
				return dataPoint.y;
			}
			if (x > dataPoint2.x)
			{
				return dataPoint2.y;
			}
			for (int i = 0; i < data.Count - 1; i++)
			{
				if (x >= data[i].x && x <= data[i + 1].x)
				{
					dataPoint = data[i];
					dataPoint2 = data[i + 1];
					break;
				}
			}
			return Mathf.Lerp(dataPoint.y, dataPoint2.y, (x - dataPoint.x) / (dataPoint2.x - dataPoint.x));
		}

		private List<DataPoint> data = new List<DataPoint>();

		private struct DataPoint
		{
			public DataPoint(float x, float y)
			{
				this.x = x;
				this.y = y;
			}

			public float x;

			public float y;
		}
	}
}
