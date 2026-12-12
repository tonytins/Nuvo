// swift-tools-version: 6.3

// PageMake's pgmk lays out and draws a page for Nuvo's design view with raylib, and says where it drew each
// element and character. It began as Depot's depot-render, without Hudini, which draws interfaces rather than pages.

import PackageDescription

let package = Package(
    name: "PageMake",
    // macOS 15 is raylib-swift's floor: a Mutex guards SetTraceLogCallback's handler.
    platforms: [.macOS(.v15)],
    dependencies: [
        .package(url: "https://github.com/tonytins/raylib-swift", branch: "main"),
        // What pgmk says on standard error, at a level Nuvo reads.
        .package(url: "https://github.com/apple/swift-log", from: "1.18.0"),
    ],
    targets: [
        // Requests, layout, and page maps, which can be tested without a window, and the renderer, which needs one.
        .target(
            name: "PageMake",
            dependencies: [
                .product(name: "Raylib", package: "raylib-swift"),
                .product(name: "Logging", package: "swift-log"),
            ],
            resources: [.copy("Resources/fonts")]
        ),
        .executableTarget(
            name: "pgmk",
            dependencies: ["PageMake", .product(name: "Logging", package: "swift-log")]
        ),
        .testTarget(
            name: "PageMakeTests",
            dependencies: ["PageMake"]
        ),
    ],
    swiftLanguageModes: [.v6]
)
