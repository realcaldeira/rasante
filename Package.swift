// swift-tools-version: 6.2
import PackageDescription

let package = Package(
  name: "Rasante",
  platforms: [.macOS("26.0")],
  targets: [
    .target(name: "RasanteCore"),
    .target(name: "RasanteMac", dependencies: ["RasanteCore"]),
    .executableTarget(name: "Rasante", dependencies: ["RasanteCore", "RasanteMac"]),
    .testTarget(name: "RasanteCoreTests", dependencies: ["RasanteCore"]),
    .testTarget(name: "RasanteTests", dependencies: ["Rasante", "RasanteMac"]),
  ]
)
