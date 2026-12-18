using System;

namespace CookieRunVS2026;

internal sealed class PreparedSound
{
	private static readonly double[] HalfSampleKernel = MakeKernel();

	internal string Key { get; }

	internal float[] Samples { get; }

	internal PreparedSound(string key, float[] samples)
	{
		Key = key;
		Samples = samples;
	}

	internal static PreparedSound FromMono22050(string key, byte[] pcm)
	{
		int num = pcm.Length / 2;
		float[] array = new float[num * 2];
		ReadOnlySpan<double> readOnlySpan = HalfSampleKernel;
		for (int i = 0; i < num; i++)
		{
			array[i * 2] = (float)(short)(pcm[i * 2] | (pcm[i * 2 + 1] << 8)) / 32768f;
			double num2 = 0.0;
			for (int j = 0; j < readOnlySpan.Length; j++)
			{
				int num3 = i + j - 15;
				if ((uint)num3 < (uint)num)
				{
					num2 += (double)(short)(pcm[num3 * 2] | (pcm[num3 * 2 + 1] << 8)) * readOnlySpan[j];
				}
			}
			array[i * 2 + 1] = (float)(num2 / 32768.0);
		}
		return new PreparedSound(key, array);
	}

	private static double[] MakeKernel()
	{
		double[] array = new double[32];
		double num = 0.0;
		for (int i = 0; i < array.Length; i++)
		{
			double num2 = (double)i - 15.5;
			array[i] = Math.Sin(Math.PI * num2) / (Math.PI * num2) * (0.5 + 0.5 * Math.Cos(Math.PI * num2 / 16.0));
			num += array[i];
		}
		for (int j = 0; j < array.Length; j++)
		{
			array[j] /= num;
		}
		return array;
	}
}
