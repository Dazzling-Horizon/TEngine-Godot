# The pinned fallback shaper consumes pixel advances but FreeType returns 26.6 units.
# Limit the conversion to the FT_Get_Kerning branch. User-provided kerning maps use pixels.
param([Parameter(Mandatory=$true)][string]$SdkRoot)
$ErrorActionPreference='Stop'
$path=Join-Path $SdkRoot 'extern/godot/modules/text_server_fb/text_server_fb.cpp'
$code=[IO.File]::ReadAllText($path)
$start=$code.IndexOf('FT_Get_Kerning(fd->face, glyph_a, glyph_b, FT_KERNING_DEFAULT, &delta);')
if ($start -lt 0) {throw 'Unsupported Godot fallback text server.'}
$end=$code.IndexOf('#endif',$start)
$region=$code.Substring($start,$end-$start)
if ($region.Contains('Vector2(delta.x / 64.0, delta.y / 64.0)')) {return}
if ([regex]::Matches($region,'Vector2\(delta\.x, delta\.y\)').Count -ne 4) {throw 'Review kerning conversion against the new Godot sources.'}
$converted=$region.Replace('Vector2(delta.x, delta.y)','Vector2(delta.x / 64.0, delta.y / 64.0)')
[IO.File]::WriteAllText($path,$code.Substring(0,$start)+$converted+$code.Substring($end))
