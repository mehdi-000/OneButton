#!/bin/bash
# Synthesised accent sounds for the shorts (no third-party samples needed).
set -e
cd "$(dirname "$0")"
# Record scratch: a fast pitch wobble with a noisy edge, 0.4 s.
ffmpeg -v error -y -f lavfi -i "aevalsrc='0.6*sin(2*PI*(220+1400*sin(2*PI*7*t)*exp(-3*t))*t)*exp(-4*t)|0.6*sin(2*PI*(220+1400*sin(2*PI*7*t)*exp(-3*t))*t)*exp(-4*t)':s=48000:d=0.4" \
  -f lavfi -i "anoisesrc=d=0.4:c=pink:a=0.25" -filter_complex "[1:a]highpass=f=1500,afade=t=out:d=0.4,aformat=channel_layouts=stereo[n];[0:a][n]amix=inputs=2:normalize=0,alimiter=limit=0.9" scratch.wav
# Rewind whoosh: rising filtered noise, 0.6 s.
ffmpeg -v error -y -f lavfi -i "anoisesrc=d=0.6:c=pink:a=0.6" -af "highpass=f=300,lowpass=f=6000,afade=t=in:d=0.5:curve=exp,afade=t=out:st=0.5:d=0.1,aformat=channel_layouts=stereo" whoosh.wav
