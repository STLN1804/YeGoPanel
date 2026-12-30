$ErrorActionPreference = 'Stop'
if (-not ('YeGoPanelShaderCompiler' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Runtime.InteropServices;
public static class YeGoPanelShaderCompiler
{
    [DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi)]
    static extern int D3DCompile(byte[] source, UIntPtr length, string name, IntPtr macros,
        IntPtr include, string entry, string target, uint flags, uint flags2, out IntPtr code, out IntPtr errors);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate IntPtr Accessor(IntPtr blob);

    static IntPtr Read(IntPtr blob, int index)
    {
        IntPtr proc = Marshal.ReadIntPtr(Marshal.ReadIntPtr(blob), index * IntPtr.Size);
        return ((Accessor)Marshal.GetDelegateForFunctionPointer(proc, typeof(Accessor)))(blob);
    }

    public static void Compile(string input, string output)
    {
        var source = File.ReadAllBytes(input);
        IntPtr code, errors;
        int hr = D3DCompile(source, (UIntPtr)source.Length, Path.GetFileName(input),
            IntPtr.Zero, IntPtr.Zero, "main", "ps_2_0", 1u << 15, 0, out code, out errors);
        try {
            if (hr < 0) throw new Exception(errors == IntPtr.Zero ? hr.ToString() : Marshal.PtrToStringAnsi(Read(errors, 3)));
            var bytes = new byte[Read(code, 4).ToInt32()];
            Marshal.Copy(Read(code, 3), bytes, 0, bytes.Length);
            File.WriteAllBytes(output, bytes);
        } finally {
            if (code != IntPtr.Zero) Marshal.Release(code);
            if (errors != IntPtr.Zero) Marshal.Release(errors);
        }
    }
}
'@
}
[YeGoPanelShaderCompiler]::Compile("$PSScriptRoot\LiquidGlass.hlsl", "$PSScriptRoot\LiquidGlass.ps")
