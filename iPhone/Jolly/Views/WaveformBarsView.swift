import SwiftUI

/// Exact 5-bar Dynamic Island waveform spectrum ported from desktop `MainWindow.cs`.
struct WaveformBarsView: View {
    let state: BotState
    let micLevel: Double
    var barWidth: CGFloat = 3.0
    var maxHeight: CGFloat = 20.0
    var spacing: CGFloat = 3.2

    private let barCount = 5
    private let envelopes: [Double] = [0.49, 0.85, 1.0, 0.85, 0.49]

    var body: some View {
        TimelineView(.animation(minimumInterval: 1.0 / 30.0)) { context in
            let t = context.date.timeIntervalSinceReferenceDate
            HStack(spacing: spacing) {
                ForEach(0..<barCount, id: \.self) { i in
                    let h = barHeight(index: i, time: t)
                    Capsule()
                        .fill(barColor(index: i, time: t))
                        .frame(width: barWidth, height: max(3.0, h))
                }
            }
            .frame(height: maxHeight)
        }
    }

    private func barHeight(index i: Int, time t: TimeInterval) -> CGFloat {
        let env = envelopes[i]
        let phase = t * speed + Double(i) * 0.72
        let wave = (sin(phase) + 1.0) * 0.5

        switch state {
        case .listening:
            let reactive = 0.28 + micLevel * 0.72
            return CGFloat(3.5 + (Double(maxHeight) - 4.0) * env * reactive * (0.55 + 0.45 * wave))
        case .thinking:
            let pulse = (sin(t * 4.4 + Double(i) * 0.85) + 1.0) * 0.5
            return CGFloat(3.5 + 8.5 * env * pulse)
        case .talking:
            let talkWave = (sin(t * 9.2 + Double(i) * 1.15) * 0.6 + sin(t * 5.7 - Double(i) * 0.7) * 0.4 + 1.0) * 0.5
            return CGFloat(4.0 + (Double(maxHeight) - 4.5) * env * (0.32 + 0.68 * talkWave))
        case .standby:
            let gentle = (sin(t * 1.9 + Double(i) * 0.55) + 1.0) * 0.5
            return CGFloat(3.2 + 5.2 * env * gentle)
        case .idle:
            return CGFloat(3.2 + 4.0 * env * (0.35 + 0.65 * wave))
        }
    }

    private func barColor(index i: Int, time t: TimeInterval) -> Color {
        switch state {
        case .listening:
            return i.isMultiple(of: 2) ? JollyTheme.listening : JollyTheme.listeningAlt
        case .thinking:
            return JollyTheme.indigo.opacity(0.65 + 0.35 * ((sin(t * 4.0 + Double(i) * 0.7) + 1) * 0.5))
        case .talking:
            return i.isMultiple(of: 2) ? JollyTheme.talking : JollyTheme.talkingAlt
        case .standby:
            return JollyTheme.listening.opacity(0.55 + 0.30 * ((sin(t * 1.8 + Double(i) * 0.5) + 1) * 0.5))
        case .idle:
            return JollyTheme.idleBar
        }
    }

    private var speed: Double {
        switch state {
        case .listening: return 6.2
        case .thinking: return 4.2
        case .talking: return 8.4
        case .standby: return 1.8
        case .idle: return 1.4
        }
    }
}
