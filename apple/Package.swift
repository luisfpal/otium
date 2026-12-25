// swift-tools-version: 6.2
import PackageDescription

let package = Package(
    name: "Otium",
    platforms: [.macOS(.v26), .iOS("26.1")],
    products: [
        .library(name: "OtiumUI", targets: ["OtiumUI"]),
        .executable(name: "OtiumMac", targets: ["OtiumMac"]),
    ],
    dependencies: [
        // VLC's engine, for every file the system's own player refuses.
        .package(url: "https://github.com/harflabs/SwiftVLC.git", exact: "1.1.0"),
    ],
    targets: [
        .target(name: "OtiumCore"),
        .target(name: "CLame"),
        .target(name: "OtiumUI", dependencies: ["OtiumCore", "CLame", .product(name: "SwiftVLC", package: "SwiftVLC")]),
        .executableTarget(name: "OtiumMac", dependencies: ["OtiumUI"]),
        .testTarget(name: "OtiumUITests", dependencies: ["OtiumUI", "OtiumCore"]),
        .testTarget(name: "OtiumCoreTests", dependencies: ["OtiumCore"]),
    ]
)
