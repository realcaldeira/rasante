#!/bin/zsh
# Desenha de novo icon/Rasante.icns. Só é preciso rodar se o desenho mudar.
set -e
cd "${0:A:h}"
work=$(mktemp -d)
swiftc -swift-version 6 -o $work/draw-icon main.swift ../Sources/Rasante/Guide.swift
$work/draw-icon $work/Rasante.iconset
iconutil -c icns -o Rasante.icns $work/Rasante.iconset
