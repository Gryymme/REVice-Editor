param([ValidateSet('FilterPreview', 'CropPreview')][string]$Shader = 'FilterPreview')

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot

Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Runtime.InteropServices;

public static class FilterShaderCompiler
{
    [DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
    private static extern int D3DCompile(byte[] source, UIntPtr size, string name,
        IntPtr defines, IntPtr include, string entry, string target, uint flags,
        uint effectFlags, out IntPtr shader, out IntPtr errors);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate IntPtr BlobPointer(IntPtr blob);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate UIntPtr BlobSize(IntPtr blob);

    private static IntPtr Method(IntPtr blob, int slot)
    {
        return Marshal.ReadIntPtr(Marshal.ReadIntPtr(blob), slot * IntPtr.Size);
    }

    public static void Compile(string input, string output)
    {
        byte[] source = File.ReadAllBytes(input);
        IntPtr shader, errors;
        int result = D3DCompile(source, (UIntPtr)source.Length, input, IntPtr.Zero, IntPtr.Zero,
            "main", "ps_2_0", 0x8000, 0, out shader, out errors);
        try
        {
            if (result < 0)
            {
                string message = errors == IntPtr.Zero ? "" :
                    Marshal.PtrToStringAnsi(Marshal.GetDelegateForFunctionPointer<BlobPointer>(Method(errors, 3))(errors));
                throw new InvalidOperationException(message, Marshal.GetExceptionForHR(result));
            }
            int length = checked((int)Marshal.GetDelegateForFunctionPointer<BlobSize>(Method(shader, 4))(shader).ToUInt64());
            var bytecode = new byte[length];
            Marshal.Copy(Marshal.GetDelegateForFunctionPointer<BlobPointer>(Method(shader, 3))(shader), bytecode, 0, length);
            File.WriteAllBytes(output, bytecode);
        }
        finally
        {
            if (shader != IntPtr.Zero) Marshal.Release(shader);
            if (errors != IntPtr.Zero) Marshal.Release(errors);
        }
    }
}
'@

[FilterShaderCompiler]::Compile((Join-Path $project "Controls/$Shader.hlsl"), (Join-Path $project "Controls/$Shader.ps"))
