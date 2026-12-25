using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Rasante.Hands.Interop;

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct DXGI_OUTPUT_DESC
{
    public fixed char Name[32];
    public RECT Frame;
    public int IsAttached, Rotation;
    public nint Monitor;
}

[StructLayout(LayoutKind.Sequential)]
internal struct DXGI_OUTDUPL_FRAME_INFO
{
    public long PresentedAt, MouseMovedAt;
    public uint Frames;
    public int AreAreasJoined, IsProtectedHidden;
    public POINT Mouse;
    public int IsMouseVisible;
    public uint MetadataSize, MouseShapeSize;
}

[StructLayout(LayoutKind.Sequential)]
internal struct D3D11_TEXTURE2D_DESC
{
    public uint Width, Height, Levels, Count, Format, Samples, SampleQuality, Usage, Binding, Access, Other;
}

[StructLayout(LayoutKind.Sequential)]
internal struct D3D11_BOX
{
    public uint Left, Top, Front, Right, Bottom, Back;
}

[StructLayout(LayoutKind.Sequential)]
internal struct D3D11_MAPPED_SUBRESOURCE
{
    public nint Pixels;
    public uint RowBytes, SliceBytes;
}

[GeneratedComInterface, Guid("AEC22FB8-76F3-4639-9BE0-28EB43A67A2E")]
internal partial interface IDXGIObject
{
    [PreserveSig] int SetPrivateData();
    [PreserveSig] int SetPrivateDataInterface();
    [PreserveSig] int GetPrivateData();
    [PreserveSig] int GetParent();
}

[GeneratedComInterface, Guid("770AAE78-F26F-4DBA-A829-253C83D1B387")]
internal partial interface IDXGIFactory1 : IDXGIObject
{
    [PreserveSig] int EnumAdapters(uint index, out nint adapter);
}

[GeneratedComInterface, Guid("2411E7E1-12AC-4CCF-BD14-9798E8534DC0")]
internal partial interface IDXGIAdapter : IDXGIObject
{
    [PreserveSig] int EnumOutputs(uint index, out nint output);
}

[GeneratedComInterface, Guid("00CDDEA8-939B-4B83-A340-A685226666CC")]
internal partial interface IDXGIOutput1 : IDXGIObject
{
    [PreserveSig] int GetDesc(out DXGI_OUTPUT_DESC description);
    [PreserveSig] int GetDisplayModeList();
    [PreserveSig] int FindClosestMatchingMode();
    [PreserveSig] int WaitForVBlank();
    [PreserveSig] int TakeOwnership();
    [PreserveSig] int ReleaseOwnership();
    [PreserveSig] int GetGammaControlCapabilities();
    [PreserveSig] int SetGammaControl();
    [PreserveSig] int GetGammaControl();
    [PreserveSig] int SetDisplaySurface();
    [PreserveSig] int GetDisplaySurfaceData();
    [PreserveSig] int GetFrameStatistics();
    [PreserveSig] int GetDisplayModeList1();
    [PreserveSig] int FindClosestMatchingMode1();
    [PreserveSig] int GetDisplaySurfaceData1();
    [PreserveSig] int DuplicateOutput(ID3D11Device device, out nint duplication);
}

[GeneratedComInterface, Guid("191CFAC3-A341-470D-B26E-A864F428319C")]
internal partial interface IDXGIOutputDuplication : IDXGIObject
{
    [PreserveSig] int GetDesc();
    [PreserveSig] int AcquireNextFrame(uint milliseconds, out DXGI_OUTDUPL_FRAME_INFO info, out nint desktop);
    [PreserveSig] int GetFrameDirtyRects();
    [PreserveSig] int GetFrameMoveRects();
    [PreserveSig] int GetFramePointerShape();
    [PreserveSig] int MapDesktopSurface();
    [PreserveSig] int UnMapDesktopSurface();
    [PreserveSig] int ReleaseFrame();
}

[GeneratedComInterface, Guid("DB6F6DDB-AC77-4E88-8253-819DF9BBF140")]
internal partial interface ID3D11Device
{
    [PreserveSig] int CreateBuffer();
    [PreserveSig] int CreateTexture1D();
    [PreserveSig] int CreateTexture2D(in D3D11_TEXTURE2D_DESC description, nint pixels, out nint texture);
}

[GeneratedComInterface, Guid("C0BFA96C-E089-44FB-8EAF-26F8796190DA")]
internal partial interface ID3D11DeviceContext
{
    [PreserveSig] int GetDevice();
    [PreserveSig] int GetPrivateData();
    [PreserveSig] int SetPrivateData();
    [PreserveSig] int SetPrivateDataInterface();
    [PreserveSig] int VSSetConstantBuffers();
    [PreserveSig] int PSSetShaderResources();
    [PreserveSig] int PSSetShader();
    [PreserveSig] int PSSetSamplers();
    [PreserveSig] int VSSetShader();
    [PreserveSig] int DrawIndexed();
    [PreserveSig] int Draw();
    [PreserveSig] int Map(nint resource, uint part, uint access, uint flags, out D3D11_MAPPED_SUBRESOURCE mapped);
    [PreserveSig] void Unmap(nint resource, uint part);
    [PreserveSig] int PSSetConstantBuffers();
    [PreserveSig] int IASetInputLayout();
    [PreserveSig] int IASetVertexBuffers();
    [PreserveSig] int IASetIndexBuffer();
    [PreserveSig] int DrawIndexedInstanced();
    [PreserveSig] int DrawInstanced();
    [PreserveSig] int GSSetConstantBuffers();
    [PreserveSig] int GSSetShader();
    [PreserveSig] int IASetPrimitiveTopology();
    [PreserveSig] int VSSetShaderResources();
    [PreserveSig] int VSSetSamplers();
    [PreserveSig] int Begin();
    [PreserveSig] int End();
    [PreserveSig] int GetData();
    [PreserveSig] int SetPredication();
    [PreserveSig] int GSSetShaderResources();
    [PreserveSig] int GSSetSamplers();
    [PreserveSig] int OMSetRenderTargets();
    [PreserveSig] int OMSetRenderTargetsAndUnorderedAccessViews();
    [PreserveSig] int OMSetBlendState();
    [PreserveSig] int OMSetDepthStencilState();
    [PreserveSig] int SOSetTargets();
    [PreserveSig] int DrawAuto();
    [PreserveSig] int DrawIndexedInstancedIndirect();
    [PreserveSig] int DrawInstancedIndirect();
    [PreserveSig] int Dispatch();
    [PreserveSig] int DispatchIndirect();
    [PreserveSig] int RSSetState();
    [PreserveSig] int RSSetViewports();
    [PreserveSig] int RSSetScissorRects();
    [PreserveSig] void CopySubresourceRegion(nint to, uint part, uint x, uint y, uint z, nint from, uint fromPart, in D3D11_BOX box);
}

internal static partial class Graphics
{
    public const int NothingNew = unchecked((int)0x887A0027), Upright = 1;
    public const uint SdkVersion = 7, SupportsBlueFirst = 0x20, BlueFirst = 87, Staging = 3, ReadByCpu = 0x20000, Read = 1;
    public static readonly Guid Resource = new("DC8E63F3-D12B-4952-B47B-5E45026A862D");

    [LibraryImport("dxgi.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial int CreateDXGIFactory1(in Guid asked, out nint factory);

    [LibraryImport("d3d11.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial int D3D11CreateDevice(IDXGIAdapter adapter, int driver, nint software, uint flags, nint levels, uint levelCount, uint version, out nint device, nint level, out nint context);
}
