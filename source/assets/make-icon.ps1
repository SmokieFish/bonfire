# 由矢量路径生成多尺寸 .ico（火里插着剑；暂停时火灭了，只剩剑）
Add-Type -AssemblyName PresentationCore, WindowsBase
function New-FlameIcon($out, $outer, $inner, $blade, $hilt, $log) {
  $pngs = foreach ($s in 16,20,24,32,48,64,128,256) {
    $v = New-Object Windows.Media.DrawingVisual; $dc = $v.RenderOpen()
    $dc.PushTransform((New-Object Windows.Media.ScaleTransform ($s/64), ($s/64)))
    $b = { param($c) New-Object Windows.Media.SolidColorBrush ([Windows.Media.ColorConverter]::ConvertFromString($c)) }
    $geo = { param($d) [Windows.Media.Geometry]::Parse($d) }
    if ($outer -and $s -ge 48) {      # 大尺寸画出参差的火舌
      $dc.PushOpacity(.85); $dc.DrawGeometry((& $b '#A63C0E'), $null, (& $geo 'M14,57 C9,50 12,43 15,38 C16,42 18,43 19,42 C17,34 20,28 25,22 C25,27 27,30 29,30 C28,23 31,17 35,10 C35,18 39,22 41,28 C42,27 43,25 43,22 C48,29 50,36 48,42 C50,41 51,39 51,37 C55,45 54,52 50,57 Z')); $dc.Pop()
      $dc.DrawGeometry((& $b $outer), $null, (& $geo 'M19,57 C15,51 17,46 20,42 C21,45 22,46 24,45 C22,38 26,33 30,27 C30,32 33,34 34,38 C36,36 37,34 37,31 C41,37 44,41 42,47 C44,46 45,45 45,43 C48,49 47,54 45,57 Z')); $dc.DrawGeometry((& $b $inner), $null, (& $geo 'M25,57 C22,52 24,48 27,45 C28,47 29,47 30,46 C29,42 31,39 33,36 C34,40 38,43 38,48 C39,48 40,47 40,46 C42,50 41,54 39,57 Z'))
    } elseif ($outer) {
      $dc.DrawGeometry((& $b $outer), $null, (& $geo 'M31,19 C35,26 50,30 50,44 C50,54 42,59 32,59 C22,59 14,54 14,44 C14,36 19,33 21,25 C25,28 27,31 27,35 C30,31 32,25 31,19 Z'))
      $dc.DrawGeometry((& $b $inner), $null, (& $geo 'M35,36 C37,41 43,44 43,50 C43,56 38,59 32,59 C26,59 21,56 21,50 C21,45 32,43 35,36 Z'))
    }
    # 剑：小尺寸加粗，不然看不见
    $f = if ($s -le 24) { 1.35 } elseif ($s -le 48) { 1.1 } else { 0.9 }
    $dc.DrawRectangle((& $b $blade), $null, (New-Object Windows.Rect (32-2.4*$f),16,(4.8*$f),42))
    $dc.DrawRectangle((& $b $hilt), $null, (New-Object Windows.Rect (32-10),11.5,20,(4.2*$f)))
    $dc.DrawRectangle((& $b $hilt), $null, (New-Object Windows.Rect (32-1.9*$f),2,(3.8*$f),11))
    $dc.DrawEllipse((& $b $hilt), $null, (New-Object Windows.Point 32,3), (2.9*$f), (2.9*$f))
    $dc.DrawGeometry((& $b $log), $null, (& $geo 'M3,63 C8,60.4 10,57.6 15,57 C18,55 22,56 25,54.6 C29,53.6 35,53.6 39,54.9 C43,55.6 46,55.4 49,57 C54,57.6 57,60.2 61,63 Z'))
    $dc.Close()
    $r = New-Object Windows.Media.Imaging.RenderTargetBitmap $s,$s,96,96,([Windows.Media.PixelFormats]::Pbgra32); $r.Render($v)
    $e = New-Object Windows.Media.Imaging.PngBitmapEncoder; $e.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($r))
    $m = New-Object IO.MemoryStream; $e.Save($m); ,@($s, $m.ToArray())
  }
  $o = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $o
  $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pngs.Count); $off = 6 + 16*$pngs.Count
  foreach ($p in $pngs) { $d = [byte]($p[0] % 256); $w.Write($d); $w.Write($d); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$p[1].Length); $w.Write([uint32]$off); $off += $p[1].Length }
  foreach ($p in $pngs) { $w.Write([byte[]]$p[1]) }
  [IO.File]::WriteAllBytes($out, $o.ToArray())
}
New-FlameIcon "$PSScriptRoot\bonfire.ico" '#E8842F' '#FFD48A' '#3A2110' '#E3D3AE' '#A3947A'
New-FlameIcon "$PSScriptRoot\cold.ico" $null $null '#A39C8C' '#A39C8C' '#6F6758'
