# Compila os .hlsl desta pasta para .cso, com o compilador que ja vem no Windows. Rode depois de mudar uma cena.
$ErrorActionPreference = 'Stop'
Add-Type -Namespace P -Name D -MemberDefinition @'
[DllImport("d3dcompiler_47.dll", CharSet = CharSet.Unicode)] public static extern int D3DCompileFromFile(string arquivo, IntPtr defs, IntPtr include, [MarshalAs(UnmanagedType.LPStr)] string entrada, [MarshalAs(UnmanagedType.LPStr)] string alvo, uint f1, uint f2, out IntPtr codigo, out IntPtr erros);
[DllImport("d3dcompiler_47.dll")] public static extern IntPtr D3DGetBlobPart(IntPtr a, UIntPtr b, int c, uint d, out IntPtr e);
[UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate IntPtr Le(IntPtr eu);
public static byte[] Bytes(IntPtr b) {
  IntPtr v = Marshal.ReadIntPtr(b);
  var p = ((Le)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(v, 3 * IntPtr.Size), typeof(Le)))(b);
  var n = (int)((Le)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(v, 4 * IntPtr.Size), typeof(Le)))(b);
  var r = new byte[n]; Marshal.Copy(p, r, 0, n); return r;
}
'@
$falhou = $false
foreach ($f in Get-ChildItem $PSScriptRoot -Filter *.hlsl) {
  $alvo = if ($f.BaseName -eq 'vertice') { 'vs_4_0' } else { 'ps_4_0' }
  $codigo = [IntPtr]::Zero; $erros = [IntPtr]::Zero
  $hr = [P.D]::D3DCompileFromFile($f.FullName, [IntPtr]::Zero, [IntPtr]1, 'main', $alvo, 0x8000, 0, [ref]$codigo, [ref]$erros)
  if ($erros -ne [IntPtr]::Zero) { [Text.Encoding]::ASCII.GetString([P.D]::Bytes($erros)) }
  if ($hr -ne 0) { "ERRO em $($f.Name)"; $falhou = $true; continue }
  [IO.File]::WriteAllBytes([IO.Path]::ChangeExtension($f.FullName, 'cso'), [P.D]::Bytes($codigo))
  "ok $($f.BaseName)"
}
if ($falhou) { exit 1 }
