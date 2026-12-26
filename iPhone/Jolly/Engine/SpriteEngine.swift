import Foundation
import SwiftUI
import UIKit

/// Pre-slices `hoodie_bot_sprite_sheet.png` (6×6 grid of 424×380 cells) and drives low-CPU frame animation.
@MainActor
final class SpriteEngine: ObservableObject {
    @Published private(set) var currentImage: UIImage?
    @Published private(set) var currentAnimation: String = "idle"
    @Published private(set) var knownAnimations: Set<String> = ["idle", "listening", "thinking", "talking", "happy", "surprised", "sleepy", "annoyed"]

    private var manifest: SpriteManifest?
    private var frames: [String: [UIImage]] = [:]
    private var frameIndex = 0
    private var timer: Timer?
    private var fallbackAnimation = "idle"

    init() {
        loadManifestAndSlice()
        play("idle", fallback: "idle")
    }

    deinit {
        timer?.invalidate()
    }

    func play(_ name: String, fallback: String = "idle") {
        let resolved = DirectiveParser.resolveAnimation(name, known: knownAnimations) ?? "idle"
        let resolvedFallback = DirectiveParser.resolveAnimation(fallback, known: knownAnimations) ?? "idle"
        fallbackAnimation = resolvedFallback

        if resolved == currentAnimation, timer != nil {
            return
        }

        currentAnimation = resolved
        frameIndex = 0
        guard let seq = frames[resolved], !seq.isEmpty else {
            return
        }

        currentImage = seq[0]
        restartTimer(for: resolved)
    }

    func pause() {
        timer?.invalidate()
        timer = nil
    }

    func resume() {
        guard timer == nil else { return }
        restartTimer(for: currentAnimation)
    }

    private func restartTimer(for name: String) {
        timer?.invalidate()
        let def = manifest?.animations[name]
        let fps = max(1.0, def?.fps ?? 5.0)
        let loop = def?.loop ?? true
        let seq = frames[name] ?? []
        guard seq.count > 1 else { return }

        timer = Timer.scheduledTimer(withTimeInterval: 1.0 / fps, repeats: true) { [weak self] _ in
            Task { @MainActor in
                guard let self, let list = self.frames[self.currentAnimation], !list.isEmpty else { return }
                if self.frameIndex + 1 < list.count {
                    self.frameIndex += 1
                    self.currentImage = list[self.frameIndex]
                } else if loop {
                    self.frameIndex = 0
                    self.currentImage = list[0]
                } else {
                    self.play(self.fallbackAnimation, fallback: self.fallbackAnimation)
                }
            }
        }
    }

    private func loadManifestAndSlice() {
        guard let manifestUrl = Bundle.main.url(forResource: "sprites", withExtension: "json"),
              let manifestData = try? Data(contentsOf: manifestUrl),
              let decoded = try? JSONDecoder().decode(SpriteManifest.self, from: manifestData) else {
            return
        }

        manifest = decoded
        knownAnimations = Set(decoded.animations.keys.map { $0.lowercased() })

        let baseName = (decoded.sheetPath as NSString).deletingPathExtension
        let ext = (decoded.sheetPath as NSString).pathExtension
        guard let sheetUrl = Bundle.main.url(forResource: baseName, withExtension: ext.isEmpty ? "png" : ext),
              let data = try? Data(contentsOf: sheetUrl),
              let uiImage = UIImage(data: data),
              let cgSheet = uiImage.cgImage else {
            return
        }

        let cellW = CGFloat(decoded.cellWidth)
        let cellH = CGFloat(decoded.cellHeight)
        var sliced: [String: [UIImage]] = [:]

        for (name, def) in decoded.animations {
            let key = name.lowercased()
            let indices: [Int]
            if let seq = def.frameSequence, !seq.isEmpty {
                indices = seq
            } else {
                indices = Array(0..<max(1, def.frames))
            }

            var animFrames: [UIImage] = []
            animFrames.reserveCapacity(indices.count)
            for col in indices {
                guard col >= 0, col < decoded.columns, def.row >= 0, def.row < decoded.rows else { continue }
                let rect = CGRect(
                    x: CGFloat(col) * cellW,
                    y: CGFloat(def.row) * cellH,
                    width: cellW,
                    height: cellH
                )
                if let cropped = cgSheet.cropping(to: rect) {
                    animFrames.append(UIImage(cgImage: cropped, scale: 1.0, orientation: .up))
                }
            }
            if !animFrames.isEmpty {
                sliced[key] = animFrames
            }
        }
        frames = sliced
    }
}
