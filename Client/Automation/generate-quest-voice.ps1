<#
.SYNOPSIS
Generates Unity quest voice clips and subtitle timings from the API's Polish and English dialogue.

.DESCRIPTION
Install Piper into the Python environment used to run this script.
python -m pip install piper-tts==1.8.0

Download each model's .onnx and .onnx.json files into Client/Logs/QuestVoicePiper.
The pinned Darkman and Joe models use the CC0 rdh base and CC0 voice datasets.
https://huggingface.co/rhasspy/piper-voices/tree/e9c8a39444359388adaa94255becb37a5a2b8e51/pl/pl_PL/darkman/medium
https://huggingface.co/rhasspy/piper-voices/tree/e9c8a39444359388adaa94255becb37a5a2b8e51/en/en_US/joe/medium

Use -Language and -QuestId to regenerate individual quests after editing dialogue.
Synthesis runs locally and preserves the Unity GUIDs of existing assets.
Each -timing.json stores the source text and the starting PCM sample for each subtitle page.

.EXAMPLE
./generate-quest-voice.ps1 -Language pl -QuestId 17
#>
param(
    [string]$ToolDirectory = (Join-Path $PSScriptRoot "../Logs/QuestVoicePiper"),
    [string]$Python = "python",
    [ValidateSet("pl", "en")]
    [string[]]$Language = @("pl", "en"),
    [ValidateRange(1, 32767)]
    [int[]]$QuestId
)

$ErrorActionPreference = "Stop"

$clientPath = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$repoPath = (Resolve-Path (Join-Path $clientPath "..")).Path
$toolPath = (Resolve-Path -LiteralPath $ToolDirectory).Path
$resourcePath = Join-Path $clientPath "Assets/Resources/QuestVoice"
$translationPath = Join-Path $repoPath "API/src/API/wwwroot/i18n"
$voices = @{
    pl = "pl_PL-darkman-medium.onnx"
    en = "en_US-joe-medium.onnx"
}
$stages = [ordered]@{
    offer = "Description"
    complete = "CompleteDescription"
}

$enumSource = Get-Content -LiteralPath (Join-Path $repoPath "API/src/Domain/Enums/QuestEnum.cs") -Raw
$enumBody = [regex]::Match($enumSource, '(?ms)public enum QuestEnum : short\s*\{\s*(?<body>.*?)^\}').Groups["body"].Value
$quests = @{}
$id = 0

foreach ($line in ($enumBody -split '\r?\n')) {
    $entry = $line.Trim()

    if (!$entry -or $entry.StartsWith("[") -or $entry.StartsWith("//")) {
        continue
    }

    if ($entry -notmatch '^(?<name>\w+)\s*(?:=\s*(?<id>\d+))?,?\s*(?://.*)?$') {
        throw "Unexpected QuestEnum declaration: $entry"
    }

    if ($Matches["id"]) {
        $id = [int]$Matches["id"]
    }

    if ($id -gt 0) {
        $quests.Add($id, $Matches["name"])
    }

    $id++
}

if ($quests.Count -eq 0) {
    throw "No playable quests found in the API QuestEnum."
}

$selectedIds = if ($QuestId) { $QuestId | Sort-Object -Unique } else { $quests.Keys | Sort-Object }

foreach ($id in $selectedIds) {
    if (!$quests.ContainsKey($id)) {
        throw "Quest $id is missing from the API QuestEnum."
    }
}

function Write-UnityMeta([string]$AssetPath, [string]$Importer) {
    $metaPath = "$AssetPath.meta"

    if (!(Test-Path -LiteralPath $metaPath)) {
        $guid = [guid]::NewGuid().ToString("N")
        [System.IO.File]::WriteAllText($metaPath, "fileFormatVersion: 2`nguid: $guid`n$Importer`n")
    }
}

$folderImporter = @'
folderAsset: yes
DefaultImporter:
  externalObjects: {}
  userData:
  assetBundleName:
  assetBundleVariant:
'@
$audioImporter = @'
AudioImporter:
  externalObjects: {}
  serializedVersion: 8
  defaultSettings:
    serializedVersion: 2
    loadType: 1
    sampleRateSetting: 0
    sampleRateOverride: 44100
    compressionFormat: 1
    quality: 0.65
    conversionMode: 0
    preloadAudioData: 1
  platformSettingOverrides: {}
  forceToMono: 0
  normalize: 0
  loadInBackground: 0
  ambisonic: 0
  3D: 0
  userData:
  assetBundleName:
  assetBundleVariant:
'@
$textImporter = @'
TextScriptImporter:
  externalObjects: {}
  userData:
  assetBundleName:
  assetBundleVariant:
'@
$synthesize = @'
import json
import re
import sys
import wave
from pathlib import Path

model_path, manifest_path, local_packages = map(Path, sys.argv[1:])
if local_packages.is_dir():
    sys.path.insert(0, str(local_packages))

from piper import PiperVoice

MAX_PAGE_LENGTH = 100
SENTENCE_GAP_SECONDS = 0.12
FRAGMENT_GAP_SECONDS = 0.06


def split_pages(text):
    normalized = " ".join(text.split())

    for sentence in re.split(r"(?<=[.!?…])\s+", normalized):
        while len(sentence) > MAX_PAGE_LENGTH:
            prefix = sentence[: MAX_PAGE_LENGTH + 1]
            breaks = list(re.finditer(r"[,;:—]\s", prefix))
            split = breaks[-1].end() if breaks and breaks[-1].end() >= 40 else prefix.rfind(" ")

            if split <= 0:
                raise ValueError(f"Dialogue contains a word too long to fit: {sentence}")

            yield sentence[:split].rstrip(), FRAGMENT_GAP_SECONDS
            sentence = sentence[split:].lstrip()

        if sentence:
            yield sentence, SENTENCE_GAP_SECONDS


voice = PiperVoice.load(model_path)
lines = json.loads(manifest_path.read_text(encoding="utf-8"))
sample_rate = voice.config.sample_rate

for line in lines:
    clip_path = Path(line["output_file"])
    pages = list(split_pages(line["text"]))
    timings = []

    with wave.open(str(clip_path), "wb") as output:
        output.setparams((1, 2, sample_rate, 0, "NONE", "not compressed"))

        for index, (page, gap) in enumerate(pages):
            start = output.tell()
            voice.synthesize_wav(page, output, set_wav_format=False)

            if output.tell() <= start:
                raise ValueError(f"Piper returned no audio for page {index + 1} of {clip_path.name}")

            timings.append({"startSample": start, "text": page})

            if index + 1 < len(pages):
                output.writeframes(b"\0\0" * round(sample_rate * gap))

    timing = {"text": line["text"], "sampleRate": sample_rate, "pages": timings}
    timing_path = Path(line["timing_file"])
    timing_path.write_text(json.dumps(timing, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
'@

foreach ($requestedLocale in ($Language | Sort-Object -Unique)) {
    $locale = $requestedLocale.ToLowerInvariant()
    $model = Join-Path $toolPath $voices[$locale]
    $translations = Get-Content -LiteralPath (Join-Path $translationPath "$locale.json") -Raw -Encoding UTF8 | ConvertFrom-Json

    if (!(Test-Path -LiteralPath $model -PathType Leaf) -or !(Test-Path -LiteralPath "$model.json" -PathType Leaf)) {
        throw "Missing model or configuration for $locale. Expected $model and $model.json."
    }

    $workingPath = Join-Path $clientPath "Logs/QuestVoicePiper/output-$([guid]::NewGuid().ToString("N"))"
    $outputPath = Join-Path $resourcePath $locale
    $pythonScript = Join-Path $workingPath "synthesize.py"
    $manifest = Join-Path $workingPath "dialogue.json"
    $localPackages = Join-Path $toolPath "python-packages"
    $lines = foreach ($id in $selectedIds) {
        foreach ($stage in $stages.GetEnumerator()) {
            $key = $quests[$id] + $stage.Value
            $line = $translations.$key

            if ([string]::IsNullOrWhiteSpace($line)) {
                throw "Missing dialogue '$key' in $locale.json."
            }

            @{
                text = $line
                output_file = (Join-Path $workingPath "$id-$($stage.Key).wav")
                timing_file = (Join-Path $workingPath "$id-$($stage.Key)-timing.json")
            }
        }
    }

    New-Item -Path $workingPath -ItemType Directory -Force | Out-Null

    try {
        Write-Host "Generating $($lines.Count) quest voice clips for $locale."

        [IO.File]::WriteAllText($pythonScript, $synthesize)
        [IO.File]::WriteAllText($manifest, (ConvertTo-Json -InputObject @($lines) -Compress))

        & $Python $pythonScript $model $manifest $localPackages

        if ($LASTEXITCODE -ne 0) {
            throw "Piper synthesis failed for $locale with exit code $LASTEXITCODE."
        }

        foreach ($line in $lines) {
            $clip = Get-Item -LiteralPath $line.output_file
            $timing = Get-Item -LiteralPath $line.timing_file

            if ($clip.Length -le 44 -or $timing.Length -eq 0) {
                throw "Piper did not produce audio and subtitle timing for $($clip.Name) in $locale."
            }
        }

        New-Item -Path $outputPath -ItemType Directory -Force | Out-Null
        Write-UnityMeta $resourcePath $folderImporter
        Write-UnityMeta $outputPath $folderImporter

        foreach ($line in $lines) {
            $clipPath = Join-Path $outputPath (Split-Path $line.output_file -Leaf)
            $timingPath = Join-Path $outputPath (Split-Path $line.timing_file -Leaf)

            Copy-Item -LiteralPath $line.output_file -Destination $clipPath -Force
            Copy-Item -LiteralPath $line.timing_file -Destination $timingPath -Force
            Write-UnityMeta $clipPath $audioImporter
            Write-UnityMeta $timingPath $textImporter
        }

        Write-Host "Updated $($lines.Count) quest voice clips and subtitles in $outputPath."
    }
    finally {
        Get-ChildItem -LiteralPath $workingPath -File | Remove-Item
        Remove-Item -LiteralPath $workingPath
    }
}
