using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class BeamLightMask : PointLightMask
	{
		private void Update()
		{
			UpdateMesh();
		}

		public override void UpdateMesh()
		{
			if (borderMesh == null && border != null)
			{
				borderMesh = border.GetComponent<MeshFilter>().mesh;
			}
			if (mesh.vertices.Length != vertexCount * 2 || radius != lastRadius || angle != lastAngle || cutHeight != lastCutHeight)
			{
				if (vertexCount % 2 == 0)
				{
					vertexCount++;
				}
				mesh.Clear();
				newVertices = new Vector3[vertexCount * 2];
				newTriangles = new int[(vertexCount - 1) * 6];
				int num = vertexCount;
				int num2 = 0;
				for (int i = 0; i < newTriangles.Length / 2; i += 3)
				{
					if (num2 < vertexCount / 2)
					{
						newTriangles[i] = num2;
						newTriangles[i + 1] = num;
						newTriangles[i + 2] = num2 + 1;
					}
					else
					{
						newTriangles[i] = num2;
						newTriangles[i + 1] = num + 1;
						newTriangles[i + 2] = num2 + 1;
					}
					num2++;
					num++;
				}
				num = vertexCount;
				num2 = 0;
				for (int j = newTriangles.Length / 2; j < newTriangles.Length; j += 3)
				{
					if (num2 < vertexCount / 2)
					{
						newTriangles[j] = num;
						newTriangles[j + 1] = num + 1;
						newTriangles[j + 2] = num2 + 1;
					}
					else
					{
						newTriangles[j] = num;
						newTriangles[j + 1] = num + 1;
						newTriangles[j + 2] = num2;
					}
					num2++;
					num++;
				}
				float num3 = angle * 0.0174532924f;
				float f = 1.57079637f - num3 / 2f;
				float f2 = 1.57079637f + num3 / 2f;
				float d = cutHeight / Mathf.Cos(num3 / 2f);
				Vector3 vector = new Vector3(radius * Mathf.Cos(f2), radius * Mathf.Sin(f2));
				Vector3 a = new Vector3(radius * Mathf.Cos(f), radius * Mathf.Sin(f));
				Vector3 vector2 = vector.normalized * d;
				Vector3 vector3 = a.normalized * d;
				Vector3 vector4 = vector3 - vector2;
				float num4 = Vector3.Distance(vector3, vector2);
				float d2 = num4 / (float)(vertexCount - 1);
				int num5 = 0;
				newVertices[newVertices.Length / 2 - 1] = vector3;
				for (int k = 0; k < newVertices.Length / 2 - 1; k++)
				{
					newVertices[k] = vector2 + vector4.normalized * (float)num5 * d2;
					num5++;
				}
				float[] array = new float[vertexCount];
				float num6 = num3 / 2f;
				array[0] = -num6;
				array[array.Length - 1] = 3.14159274f + num6;
				float num7 = (3.14159274f + 2f * num6) / (float)(vertexCount - 1);
				for (int l = 1; l < array.Length - 1; l++)
				{
					array[l] = array[0] + (float)l * num7;
				}
				float num8 = num3 / 2f;
				float f3 = 1.57079637f - num8;
				Vector3 b = new Vector3((vector.x + a.x) / 2f, (vector.y + a.y) / 2f);
				float magnitude = (a - b).magnitude;
				float num9 = magnitude / Mathf.Tan(f3);
				arcCenter = new Vector3(b.x, b.y + num9);
				float num10 = num9 / Mathf.Cos(f3);
				num5 = array.Length - 1;
				for (int m = vertexCount; m < newVertices.Length; m++)
				{
					float x = arcCenter.x + num10 * Mathf.Cos(array[num5]);
					float y = arcCenter.y + num10 * Mathf.Sin(array[num5]);
					newVertices[m] = new Vector3(x, y);
					num5--;
				}
				newUV = new Vector2[newVertices.Length];
				for (int n = 0; n < newUV.Length; n++)
				{
					newUV[n] = new Vector2(newVertices[n].x, newVertices[n].y);
				}
				if (border != null)
				{
					vector2 = new Vector3(vector2.x - borderWidth * Mathf.Sin(0.7853982f), vector2.y - borderWidth * Mathf.Cos(0.7853982f));
					vector3 = new Vector3(vector3.x + borderWidth * Mathf.Sin(0.7853982f), vector3.y - borderWidth * Mathf.Cos(0.7853982f));
					vector4 = vector3 - vector2;
					num4 = Vector3.Distance(vector3, vector2);
					d2 = num4 / (float)(vertexCount - 1);
					num5 = 0;
					Vector3[] array2 = new Vector3[newVertices.Length];
					array2[array2.Length / 2 - 1] = vector3;
					for (int num11 = 0; num11 < array2.Length / 2 - 1; num11++)
					{
						array2[num11] = vector2 + vector4.normalized * (float)num5 * d2;
						num5++;
					}
					array = new float[vertexCount];
					num6 = num3 / 2f;
					array[0] = -num6;
					array[array.Length - 1] = 3.14159274f + num6;
					num7 = (3.14159274f + 2f * num6) / (float)(vertexCount - 1);
					for (int num12 = 1; num12 < array.Length - 1; num12++)
					{
						array[num12] = array[0] + (float)num12 * num7;
					}
					num10 += borderWidth;
					colliderSize = num10;
					num5 = array.Length - 1;
					for (int num13 = vertexCount; num13 < array2.Length; num13++)
					{
						float x2 = arcCenter.x + num10 * Mathf.Cos(array[num5]);
						float y2 = arcCenter.y + num10 * Mathf.Sin(array[num5]);
						array2[num13] = new Vector3(x2, y2);
						num5--;
					}
					borderMesh.vertices = array2;
					borderMesh.uv = newUV;
					borderMesh.triangles = newTriangles;
					borderMesh.RecalculateNormals();
					borderMesh.RecalculateBounds();
				}
				mesh.vertices = newVertices;
				mesh.uv = newUV;
				mesh.triangles = newTriangles;
				mesh.RecalculateNormals();
				mesh.RecalculateBounds();
				lastRadius = radius;
				lastAngle = angle;
				lastCutHeight = cutHeight;
			}
		}

		public float angle = 90f;

		public float cutHeight = 1f;

		public Vector3 arcCenter;

		private float lastAngle;

		private float lastCutHeight;
	}
}
