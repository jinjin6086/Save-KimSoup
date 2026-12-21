using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace CookieRunVS2026;

internal sealed class GpuVfxDevice : IDisposable
{
	private struct Rational
	{
		public uint Numerator;

		public uint Denominator;
	}

	private struct ModeDesc
	{
		public uint Width;

		public uint Height;

		public Rational RefreshRate;

		public uint Format;

		public uint ScanlineOrdering;

		public uint Scaling;
	}

	private struct SampleDesc
	{
		public uint Count;

		public uint Quality;
	}

	private struct SwapChainDesc
	{
		public ModeDesc BufferDesc;

		public SampleDesc SampleDesc;

		public uint BufferUsage;

		public uint BufferCount;

		public nint OutputWindow;

		public int Windowed;

		public uint SwapEffect;

		public uint Flags;
	}

	private struct Texture2DDesc
	{
		public uint Width;

		public uint Height;

		public uint MipLevels;

		public uint ArraySize;

		public uint Format;

		public SampleDesc SampleDesc;

		public uint Usage;

		public uint BindFlags;

		public uint CpuAccessFlags;

		public uint MiscFlags;
	}

	private struct BufferDesc
	{
		public uint ByteWidth;

		public uint Usage;

		public uint BindFlags;

		public uint CpuAccessFlags;

		public uint MiscFlags;

		public uint StructureByteStride;
	}

	private struct SubresourceData
	{
		public nint Data;

		public uint RowPitch;

		public uint SlicePitch;
	}

	private struct ShaderResourceViewDesc
	{
		public uint Format;

		public uint Dimension;

		public uint MostDetailedMip;

		public uint MipLevels;

		public uint FirstArraySlice;

		public uint ArraySize;
	}

	private struct MappedSubresource
	{
		public nint Data;

		public uint RowPitch;

		public uint DepthPitch;
	}

	private struct Viewport
	{
		public float TopLeftX;

		public float TopLeftY;

		public float Width;

		public float Height;

		public float MinDepth;

		public float MaxDepth;
	}

	private struct SamplerDesc
	{
		public uint Filter;

		public uint AddressU;

		public uint AddressV;

		public uint AddressW;

		public float MipLodBias;

		public uint MaxAnisotropy;

		public uint ComparisonFunc;

		public float BorderR;

		public float BorderG;

		public float BorderB;

		public float BorderA;

		public float MinLod;

		public float MaxLod;
	}

	private struct RasterizerDesc
	{
		public uint FillMode;

		public uint CullMode;

		public int FrontCounterClockwise;

		public int DepthBias;

		public float DepthBiasClamp;

		public float SlopeScaledDepthBias;

		public int DepthClipEnable;

		public int ScissorEnable;

		public int MultisampleEnable;

		public int AntialiasedLineEnable;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct AdapterDesc
	{
		public unsafe fixed char Description[128];

		public uint VendorId;

		public uint DeviceId;

		public uint SubSysId;

		public uint Revision;

		public nuint DedicatedVideoMemory;

		public nuint DedicatedSystemMemory;

		public nuint SharedSystemMemory;

		public uint AdapterLuidLow;

		public int AdapterLuidHigh;
	}

	private const uint Bgra8 = 87u;

	private const uint ShaderResource = 8u;

	private const uint RenderTarget = 32u;

	private const uint CpuWrite = 65536u;

	private const uint CpuRead = 131072u;

	private readonly object gate = new object();

	private nint device;

	private nint context;

	private nint swapChain;

	private nint backBuffer;

	private nint output;

	private nint outputView;

	private nint sceneTexture;

	private nint sceneView;

	private nint vertexShader;

	private nint pixelShader;

	private nint sampler;

	private nint constantsBuffer;

	private nint rasterizer;

	private nint captureTexture;

	private nint blueBeamTexture;

	private nint blueBeamView;

	private nint pinkBeamTexture;

	private nint pinkBeamView;

	private nint collisionTexture;

	private nint collisionView;

	private nint detonationTexture;

	private nint detonationView;

	private int width;

	private int height;

	private int sceneWidth;

	private int sceneHeight;

	private bool disposed;

	private bool hasFrame;

	public string BackendName { get; private set; } = "Direct3D 11";

	public bool IsHardware { get; private set; }

	public GpuVfxDevice(nint hwnd, int width, int height, string shaderPath, bool allowWarp = true)
	{
		if (hwnd == IntPtr.Zero)
		{
			throw new ArgumentException("A valid control HWND is required.", "hwnd");
		}
		this.width = Math.Max(1, width);
		this.height = Math.Max(1, height);
		try
		{
			CreateDevice(hwnd, allowWarp);
			CreateShaders(File.ReadAllText(shaderPath), shaderPath);
			CreatePipelineResources();
			CreateOutputResources();
		}
		catch
		{
			Dispose();
			throw;
		}
	}

	public unsafe void SetBeamTextures(IReadOnlyList<Bitmap> blue, IReadOnlyList<Bitmap> pink)
	{
		ArgumentNullException.ThrowIfNull(blue, "blue");
		ArgumentNullException.ThrowIfNull(pink, "pink");
		lock (gate)
		{
			ThrowIfDisposed();
			nint texture = 0;
			nint view = 0;
			nint texture2 = 0;
			nint view2 = 0;
			try
			{
				CreateBeamTextureArray(blue, "blue", out texture, out view);
				CreateBeamTextureArray(pink, "pink", out texture2, out view2);
				nint* ptr = stackalloc nint[2];
				*ptr = 0;
				ptr[1] = 0;
				((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Vtable(context)[8])(context, 1u, 2u, ptr);
				Release(ref blueBeamView);
				Release(ref blueBeamTexture);
				Release(ref pinkBeamView);
				Release(ref pinkBeamTexture);
				blueBeamTexture = texture;
				texture = 0;
				blueBeamView = view;
				view = 0;
				pinkBeamTexture = texture2;
				texture2 = 0;
				pinkBeamView = view2;
				view2 = 0;
			}
			finally
			{
				Release(ref view2);
				Release(ref texture2);
				Release(ref view);
				Release(ref texture);
			}
		}
	}

	public unsafe void SetCollisionTextures(IReadOnlyList<Bitmap> contact)
	{
		ArgumentNullException.ThrowIfNull(contact, "contact");
		lock (gate)
		{
			ThrowIfDisposed();
			nint texture = 0;
			nint view = 0;
			try
			{
				CreateBeamTextureArray(contact, "collision", out texture, out view);
				nint num = 0;
				((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Vtable(context)[8])(context, 3u, 1u, &num);
				Release(ref collisionView);
				Release(ref collisionTexture);
				collisionTexture = texture;
				texture = 0;
				collisionView = view;
				view = 0;
			}
			finally
			{
				Release(ref view);
				Release(ref texture);
			}
		}
	}

	public unsafe void SetDetonationTextures(IReadOnlyList<Bitmap> frames)
	{
		ArgumentNullException.ThrowIfNull(frames, "frames");
		lock (gate)
		{
			ThrowIfDisposed();
			nint texture = 0;
			nint view = 0;
			try
			{
				CreateBeamTextureArray(frames, "detonation", out texture, out view);
				nint num = 0;
				((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Vtable(context)[8])(context, 4u, 1u, &num);
				Release(ref detonationView);
				Release(ref detonationTexture);
				detonationTexture = texture;
				texture = 0;
				detonationView = view;
				view = 0;
			}
			finally
			{
				Release(ref view);
				Release(ref texture);
			}
		}
	}

	public unsafe void Render(Bitmap? scene, ReadOnlySpan<float> constants, bool present = true)
	{
		if (constants.Length > 64)
		{
			throw new ArgumentException("VfxConstants contains at most 16 float4 values.", "constants");
		}
		lock (gate)
		{
			ThrowIfDisposed();
			if (scene != null)
			{
				UploadScene(scene);
			}
			Span<float> destination = stackalloc float[64];
			destination.Clear();
			constants.CopyTo(destination);
			fixed (float* ptr = destination)
			{
				((delegate* unmanaged[Stdcall]<nint, nint, uint, void*, void*, uint, uint, void>)Vtable(context)[48])(context, constantsBuffer, 0u, null, ptr, 0u, 0u);
			}
			nint num = outputView;
			((delegate* unmanaged[Stdcall]<nint, uint, nint*, nint, void>)Vtable(context)[33])(context, 1u, &num, 0);
			Viewport viewport = new Viewport
			{
				Width = width,
				Height = height,
				MaxDepth = 1f
			};
			((delegate* unmanaged[Stdcall]<nint, uint, Viewport*, void>)Vtable(context)[44])(context, 1u, &viewport);
			((delegate* unmanaged[Stdcall]<nint, nint, void>)Vtable(context)[43])(context, rasterizer);
			((delegate* unmanaged[Stdcall]<nint, nint, void>)Vtable(context)[17])(context, 0);
			((delegate* unmanaged[Stdcall]<nint, uint, void>)Vtable(context)[24])(context, 4u);
			((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)Vtable(context)[11])(context, vertexShader, null, 0u);
			((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)Vtable(context)[9])(context, pixelShader, null, 0u);
			nint num2 = ((scene == null) ? 0 : sceneView);
			((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Vtable(context)[8])(context, 0u, 1u, &num2);
			nint* ptr2 = stackalloc nint[4];
			*ptr2 = blueBeamView;
			ptr2[1] = pinkBeamView;
			ptr2[2] = collisionView;
			ptr2[3] = detonationView;
			((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Vtable(context)[8])(context, 1u, 4u, ptr2);
			nint num3 = sampler;
			((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Vtable(context)[10])(context, 0u, 1u, &num3);
			nint num4 = constantsBuffer;
			((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Vtable(context)[16])(context, 0u, 1u, &num4);
			((delegate* unmanaged[Stdcall]<nint, uint, uint, void>)Vtable(context)[13])(context, 3u, 0u);
			((delegate* unmanaged[Stdcall]<nint, uint, nint*, nint, void>)Vtable(context)[33])(context, 0u, null, 0);
			if (present)
			{
				((delegate* unmanaged[Stdcall]<nint, nint, nint, void>)Vtable(context)[47])(context, backBuffer, output);
				Check(((delegate* unmanaged[Stdcall]<nint, uint, uint, int>)Vtable(swapChain)[8])(swapChain, 0u, 0u), "IDXGISwapChain.Present");
			}
			hasFrame = true;
		}
	}

	public unsafe void Resize(int newWidth, int newHeight)
	{
		if (newWidth <= 0 || newHeight <= 0)
		{
			return;
		}
		lock (gate)
		{
			ThrowIfDisposed();
			if (width != newWidth || height != newHeight)
			{
				((delegate* unmanaged[Stdcall]<nint, uint, nint*, nint, void>)Vtable(context)[33])(context, 0u, null, 0);
				Release(ref outputView);
				Release(ref output);
				Release(ref backBuffer);
				Release(ref captureTexture);
				Check(((delegate* unmanaged[Stdcall]<nint, uint, uint, uint, uint, uint, int>)Vtable(swapChain)[13])(swapChain, 0u, (uint)newWidth, (uint)newHeight, 87u, 0u), "IDXGISwapChain.ResizeBuffers");
				width = newWidth;
				height = newHeight;
				hasFrame = false;
				CreateOutputResources();
			}
		}
	}

	public unsafe Bitmap CaptureFrame(Bitmap? reuse = null)
	{
		lock (gate)
		{
			ThrowIfDisposed();
			if (!hasFrame)
			{
				throw new InvalidOperationException("Render a frame before capturing it.");
			}
			if (captureTexture == 0)
			{
				Texture2DDesc texture2DDesc = TextureDescription(width, height, 3u, 0u, 131072u);
				nint num = 0;
				Check(((delegate* unmanaged[Stdcall]<nint, Texture2DDesc*, void*, nint*, int>)Vtable(device)[5])(device, &texture2DDesc, null, &num), "Create capture texture");
				captureTexture = num;
			}
			((delegate* unmanaged[Stdcall]<nint, nint, nint, void>)Vtable(context)[47])(context, captureTexture, output);
			MappedSubresource mappedSubresource = default;
			Check(((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, MappedSubresource*, int>)Vtable(context)[14])(context, captureTexture, 0u, 1u, 0u, &mappedSubresource), "Map capture texture");
			Bitmap bitmap = null;
			try
			{
				bitmap = reuse ?? new Bitmap(width, height, PixelFormat.Format32bppArgb);
				if (bitmap.Width != width || bitmap.Height != height)
				{
					throw new ArgumentException("Capture size mismatch");
				}
				BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, bitmap.PixelFormat);
				try
				{
					for (int i = 0; i < height; i++)
					{
						Buffer.MemoryCopy((void*)((nuint)mappedSubresource.Data + (nuint)((nint)i * (nint)mappedSubresource.RowPitch)), (void*)(bitmapData.Scan0 + i * bitmapData.Stride), Math.Abs(bitmapData.Stride), (long)width * 4L);
					}
				}
				finally
				{
					bitmap.UnlockBits(bitmapData);
				}
				return bitmap;
			}
			catch
			{
				bitmap?.Dispose();
				throw;
			}
			finally
			{
				((delegate* unmanaged[Stdcall]<nint, nint, uint, void>)Vtable(context)[15])(context, captureTexture, 0u);
			}
		}
	}

	private unsafe void CreateDevice(nint hwnd, bool allowWarp)
	{
		SwapChainDesc swapChainDesc = new SwapChainDesc
		{
			BufferDesc = new ModeDesc
			{
				Width = (uint)width,
				Height = (uint)height,
				Format = 87u
			},
			SampleDesc = new SampleDesc
			{
				Count = 1u
			},
			BufferUsage = 32u,
			BufferCount = 2u,
			OutputWindow = hwnd,
			Windowed = 1,
			SwapEffect = 0u
		};
		uint num = 45056u;
		uint num2 = 0u;
		nint instance = 0;
		nint instance2 = 0;
		nint instance3 = 0;
		int num3 = D3D11CreateDeviceAndSwapChain(0, 1u, 0, 32u, &num, 1u, 7u, &swapChainDesc, &instance3, &instance, &num2, &instance2);
		IsHardware = num3 >= 0;
		if ((num3 < 0) & allowWarp)
		{
			Release(ref instance2);
			Release(ref instance);
			Release(ref instance3);
			num3 = D3D11CreateDeviceAndSwapChain(0, 5u, 0, 32u, &num, 1u, 7u, &swapChainDesc, &instance3, &instance, &num2, &instance2);
		}
		device = instance;
		context = instance2;
		swapChain = instance3;
		Check(num3, allowWarp ? "D3D11CreateDeviceAndSwapChain (hardware then WARP)" : "D3D11CreateDeviceAndSwapChain (hardware)");
		BackendName = (IsHardware ? ("Direct3D 11 GPU · " + AdapterName()) : "Direct3D 11 WARP · CPU software rasterizer");
		Guid guid = new Guid("7b7166ec-21c7-44ae-b21a-c9ae321ae369");
		nint instance4 = 0;
		try
		{
			Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Vtable(swapChain)[6])(swapChain, &guid, &instance4), "Get DXGI factory");
			Check(((delegate* unmanaged[Stdcall]<nint, nint, uint, int>)Vtable(instance4)[8])(instance4, hwnd, 2u), "Disable exclusive-fullscreen shortcut");
		}
		finally
		{
			Release(ref instance4);
		}
	}

	private unsafe string AdapterName()
	{
		nint instance = 0;
		nint instance2 = 0;
		try
		{
			Guid guid = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
			Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)(*Vtable(device)))(device, &guid, &instance), "Query IDXGIDevice");
			Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Vtable(instance)[7])(instance, &instance2), "Get DXGI adapter");
			AdapterDesc adapterDesc = default;
			Check(((delegate* unmanaged[Stdcall]<nint, AdapterDesc*, int>)Vtable(instance2)[8])(instance2, &adapterDesc), "Get DXGI adapter description");
			return new string(adapterDesc.Description).TrimEnd('\0');
		}
		finally
		{
			Release(ref instance2);
			Release(ref instance);
		}
	}

	private unsafe void CreateShaders(string source, string sourcePath)
	{
		byte[] array = ShaderBytes(source, sourcePath, "VSMain", "vs_5_0");
		byte[] array2 = ShaderBytes(source, sourcePath, "PSMain", "ps_5_0");
		fixed (byte* ptr = array)
		{
			fixed (byte* ptr2 = array2)
			{
				nint num = 0;
				Check(((delegate* unmanaged[Stdcall]<nint, void*, nuint, nint, nint*, int>)Vtable(device)[12])(device, ptr, (nuint)array.Length, 0, &num), "Create vertex shader");
				vertexShader = num;
				num = 0;
				Check(((delegate* unmanaged[Stdcall]<nint, void*, nuint, nint, nint*, int>)Vtable(device)[15])(device, ptr2, (nuint)array2.Length, 0, &num), "Create pixel shader");
				pixelShader = num;
			}
		}
	}

	private unsafe static byte[] ShaderBytes(string source, string sourcePath, string entry, string profile)
	{
		string path = Path.ChangeExtension(sourcePath, profile.StartsWith("vs", StringComparison.Ordinal) ? "vs.cso" : "ps.cso");
		byte[] array = SHA256.HashData(Encoding.UTF8.GetBytes(source));
		try
		{
			byte[] array2 = File.ReadAllBytes(path);
			if (array2.Length > 40 && array2.Length < 16777216 && ((ReadOnlySpan<byte>)array2.AsSpan(0, 8)).SequenceEqual("GPUVFX01"u8) && ((ReadOnlySpan<byte>)array2.AsSpan(8, 32)).SequenceEqual((ReadOnlySpan<byte>)array))
			{
				return array2[40..];
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
		nint instance = Compile(source, sourcePath, entry, profile);
		try
		{
			byte[] array3 = new byte[checked((int)BlobSize(instance))];
			Marshal.Copy((nint)BlobData(instance), array3, 0, array3.Length);
			return array3;
		}
		finally
		{
			Release(ref instance);
		}
	}

	private unsafe static nint Compile(string source, string sourcePath, string entry, string profile)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(source);
		nint instance = 0;
		nint instance2 = 0;
		try
		{
			fixed (byte* source2 = bytes)
			{
				int num = D3DCompile(source2, (nuint)bytes.Length, sourcePath, 0, 0, entry, profile, 34816u, 0u, &instance, &instance2);
				if (num < 0)
				{
					string value = ((instance2 == 0) ? "No compiler diagnostics." : (Marshal.PtrToStringAnsi((nint)BlobData(instance2), checked((int)BlobSize(instance2))) ?? ""));
					throw new InvalidOperationException($"HLSL {entry} compilation failed (0x{num:X8}): {value}");
				}
			}
			nint result = instance;
			instance = 0;
			return result;
		}
		finally
		{
			Release(ref instance);
			Release(ref instance2);
		}
	}

	private unsafe void CreatePipelineResources()
	{
		BufferDesc bufferDesc = new BufferDesc
		{
			ByteWidth = 256u,
			BindFlags = 4u
		};
		nint num = 0;
		Check(((delegate* unmanaged[Stdcall]<nint, BufferDesc*, void*, nint*, int>)Vtable(device)[3])(device, &bufferDesc, null, &num), "Create VFX constant buffer");
		constantsBuffer = num;
		num = 0;
		SamplerDesc samplerDesc = new SamplerDesc
		{
			Filter = 21u,
			AddressU = 3u,
			AddressV = 3u,
			AddressW = 3u,
			MaxAnisotropy = 1u,
			ComparisonFunc = 1u,
			MaxLod = float.MaxValue
		};
		Check(((delegate* unmanaged[Stdcall]<nint, SamplerDesc*, nint*, int>)Vtable(device)[23])(device, &samplerDesc, &num), "Create linear scene sampler");
		sampler = num;
		num = 0;
		RasterizerDesc rasterizerDesc = new RasterizerDesc
		{
			FillMode = 3u,
			CullMode = 1u,
			DepthClipEnable = 1
		};
		Check(((delegate* unmanaged[Stdcall]<nint, RasterizerDesc*, nint*, int>)Vtable(device)[22])(device, &rasterizerDesc, &num), "Create fullscreen rasterizer");
		rasterizer = num;
	}

	private unsafe void CreateOutputResources()
	{
		Guid guid = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
		nint num = 0;
		Check(((delegate* unmanaged[Stdcall]<nint, uint, Guid*, nint*, int>)Vtable(swapChain)[9])(swapChain, 0u, &guid, &num), "Get swap-chain back buffer");
		backBuffer = num;
		num = 0;
		Texture2DDesc texture2DDesc = TextureDescription(width, height, 0u, 32u, 0u);
		Check(((delegate* unmanaged[Stdcall]<nint, Texture2DDesc*, void*, nint*, int>)Vtable(device)[5])(device, &texture2DDesc, null, &num), "Create persistent GPU output");
		output = num;
		num = 0;
		Check(((delegate* unmanaged[Stdcall]<nint, nint, void*, nint*, int>)Vtable(device)[9])(device, output, null, &num), "Create GPU output render-target view");
		outputView = num;
	}

	private unsafe void UploadScene(Bitmap scene)
	{
		if (scene.Width != sceneWidth || scene.Height != sceneHeight)
		{
			nint num = 0;
			((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Vtable(context)[8])(context, 0u, 1u, &num);
			Release(ref sceneView);
			Release(ref sceneTexture);
			Texture2DDesc texture2DDesc = TextureDescription(scene.Width, scene.Height, 2u, 8u, 65536u);
			nint num2 = 0;
			Check(((delegate* unmanaged[Stdcall]<nint, Texture2DDesc*, void*, nint*, int>)Vtable(device)[5])(device, &texture2DDesc, null, &num2), "Create CPU scene upload texture");
			sceneTexture = num2;
			num2 = 0;
			Check(((delegate* unmanaged[Stdcall]<nint, nint, void*, nint*, int>)Vtable(device)[7])(device, sceneTexture, null, &num2), "Create scene shader-resource view");
			sceneView = num2;
			sceneWidth = scene.Width;
			sceneHeight = scene.Height;
		}
		MappedSubresource mappedSubresource = default;
		Check(((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, MappedSubresource*, int>)Vtable(context)[14])(context, sceneTexture, 0u, 4u, 0u, &mappedSubresource), "Map CPU scene upload");
		try
		{
			BitmapData bitmapData = scene.LockBits(new Rectangle(0, 0, sceneWidth, sceneHeight), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
			try
			{
				for (int i = 0; i < sceneHeight; i++)
				{
					Buffer.MemoryCopy((void*)(bitmapData.Scan0 + i * bitmapData.Stride), (void*)((nuint)mappedSubresource.Data + (nuint)((nint)i * (nint)mappedSubresource.RowPitch)), mappedSubresource.RowPitch, (long)sceneWidth * 4L);
				}
			}
			finally
			{
				scene.UnlockBits(bitmapData);
			}
		}
		finally
		{
			((delegate* unmanaged[Stdcall]<nint, nint, uint, void>)Vtable(context)[15])(context, sceneTexture, 0u);
		}
	}

	private unsafe void CreateBeamTextureArray(IReadOnlyList<Bitmap> frames, string name, out nint texture, out nint view)
	{
		texture = 0;
		view = 0;
		int count = frames.Count;
		if ((count < 1 || count > 2048) ? true : false)
		{
			throw new ArgumentException("The " + name + " animation must contain 1 to 2048 frames.", "frames");
		}
		Bitmap bitmap = frames[0] ?? throw new ArgumentException("The " + name + " animation contains a null frame.", "frames");
		int num = bitmap.Width;
		int num2 = bitmap.Height;
		if (num > 16384 || num2 > 16384)
		{
			throw new ArgumentException("The " + name + " frame exceeds the D3D11 texture size limit.", "frames");
		}
		Dictionary<Bitmap, BitmapData> dictionary = new Dictionary<Bitmap, BitmapData>(ReferenceEqualityComparer.Instance);
		SubresourceData[] array = new SubresourceData[frames.Count];
		try
		{
			for (int i = 0; i < frames.Count; i++)
			{
				Bitmap bitmap2 = frames[i] ?? throw new ArgumentException("The " + name + " animation contains a null frame.", "frames");
				if (bitmap2.Width != num || bitmap2.Height != num2)
				{
					throw new ArgumentException("Every " + name + " animation frame must have the same dimensions.", "frames");
				}
				if (!dictionary.TryGetValue(bitmap2, out var value))
				{
					value = bitmap2.LockBits(new Rectangle(0, 0, num, num2), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
					dictionary.Add(bitmap2, value);
				}
				if (value.Stride <= 0)
				{
					throw new ArgumentException("The " + name + " animation requires top-down BGRA bitmap rows.", "frames");
				}
				array[i] = new SubresourceData
				{
					Data = value.Scan0,
					RowPitch = (uint)value.Stride,
					SlicePitch = checked((uint)(value.Stride * num2))
				};
			}
			Texture2DDesc texture2DDesc = TextureDescription(num, num2, 1u, 8u, 0u);
			texture2DDesc.ArraySize = (uint)frames.Count;
			nint num3 = 0;
			fixed (SubresourceData* ptr = array)
			{
				Check(((delegate* unmanaged[Stdcall]<nint, Texture2DDesc*, SubresourceData*, nint*, int>)Vtable(device)[5])(device, &texture2DDesc, ptr, &num3), "Create " + name + " beam texture array");
			}
			texture = num3;
			num3 = 0;
			ShaderResourceViewDesc shaderResourceViewDesc = new ShaderResourceViewDesc
			{
				Format = 87u,
				Dimension = 5u,
				MipLevels = 1u,
				ArraySize = (uint)frames.Count
			};
			Check(((delegate* unmanaged[Stdcall]<nint, nint, ShaderResourceViewDesc*, nint*, int>)Vtable(device)[7])(device, texture, &shaderResourceViewDesc, &num3), "Create " + name + " beam texture-array view");
			view = num3;
		}
		catch
		{
			Release(ref view);
			Release(ref texture);
			throw;
		}
		finally
		{
			foreach (KeyValuePair<Bitmap, BitmapData> item in dictionary)
			{
				item.Key.UnlockBits(item.Value);
			}
		}
	}

	private static Texture2DDesc TextureDescription(int width, int height, uint usage, uint bind, uint cpu)
	{
		return new Texture2DDesc
		{
			Width = (uint)width,
			Height = (uint)height,
			MipLevels = 1u,
			ArraySize = 1u,
			Format = 87u,
			SampleDesc = new SampleDesc
			{
				Count = 1u
			},
			Usage = usage,
			BindFlags = bind,
			CpuAccessFlags = cpu
		};
	}

	private unsafe static void** Vtable(nint instance)
	{
		return *(void***)instance;
	}

	private unsafe static void* BlobData(nint blob)
	{
		return ((delegate* unmanaged[Stdcall]<nint, void*>)Vtable(blob)[3])(blob);
	}

	private unsafe static nuint BlobSize(nint blob)
	{
		return ((delegate* unmanaged[Stdcall]<nint, nuint>)Vtable(blob)[4])(blob);
	}

	private static void Check(int hr, string operation)
	{
		if (hr < 0)
		{
			throw new InvalidOperationException($"{operation} failed (HRESULT 0x{hr:X8}).", Marshal.GetExceptionForHR(hr));
		}
	}

	private void ThrowIfDisposed()
	{
		ObjectDisposedException.ThrowIf(disposed, this);
	}

	private unsafe static void Release(ref nint instance)
	{
		nint num = instance;
		instance = 0;
		if (num != 0)
		{
			((delegate* unmanaged[Stdcall]<nint, uint>)Vtable(num)[2])(num);
		}
	}

	public unsafe void Dispose()
	{
		lock (gate)
		{
			if (!disposed)
			{
				disposed = true;
				if (context != 0)
				{
					((delegate* unmanaged[Stdcall]<nint, void>)Vtable(context)[110])(context);
					((delegate* unmanaged[Stdcall]<nint, void>)Vtable(context)[111])(context);
				}
				Release(ref captureTexture);
				Release(ref sceneView);
				Release(ref sceneTexture);
				Release(ref detonationView);
				Release(ref detonationTexture);
				Release(ref collisionView);
				Release(ref collisionTexture);
				Release(ref pinkBeamView);
				Release(ref pinkBeamTexture);
				Release(ref blueBeamView);
				Release(ref blueBeamTexture);
				Release(ref outputView);
				Release(ref output);
				Release(ref backBuffer);
				Release(ref rasterizer);
				Release(ref constantsBuffer);
				Release(ref sampler);
				Release(ref pixelShader);
				Release(ref vertexShader);
				Release(ref swapChain);
				Release(ref context);
				Release(ref device);
			}
		}
	}

	[DllImport("d3d11.dll", ExactSpelling = true)]
	private unsafe static extern int D3D11CreateDeviceAndSwapChain(nint adapter, uint driverType, nint software, uint flags, uint* featureLevels, uint featureLevelCount, uint sdkVersion, SwapChainDesc* swapChainDesc, nint* swapChain, nint* device, uint* chosenFeatureLevel, nint* immediateContext);

	[DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
	private unsafe static extern int D3DCompile(void* source, nuint sourceSize, string sourceName, nint defines, nint include, string entryPoint, string target, uint flags1, uint flags2, nint* code, nint* errors);
}
