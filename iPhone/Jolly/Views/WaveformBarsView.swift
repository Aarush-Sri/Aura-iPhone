import SwiftUI

/// Sleek 7-bar reactive equalizer for the minimal futuristic voice stage.
struct WaveformBarsView: View {
    let state: BotState
    let micLevel: Double
    var barWidth: CGFloat = 2.6
    var maxHeight: CGFloat = 24.0
    var spacing: CGFloat = 4.0

    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    private let barCount = 7
    private let envelopes: [Double] = [0.36, 0.62, 0.88, 1.0, 0.88, 0.62, 0.36]

    var body: some View {
        if reduceMotion {
            HStack(spacing: spacing) {
                ForEach(0..<barCount, id: \.self) { i in
                    Capsule()
                        .fill(staticColor(index: i))
                        .frame(width: barWidth, height: max(3.0, staticHeight(index: i)))
                }
            }
            .frame(height: maxHeight)
        } else {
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
    }

    private func staticHeight(index i: Int) -> CGFloat {
        let env = envelopes[i]
        switch state {
        case .listening:
            return CGFloat(3.5 + (Double(maxHeight) - 4.0) * env * max(0.25, micLevel))
        case .talking:
            return CGFloat(4.0 + (Double(maxHeight) - 6.0) * env * 0.72)
        case .thinking:
            return CGFloat(3.5 + 8.0 * env)
        case .standby:
            return CGFloat(3.2 + 5.0 * env)
        case .idle:
            return CGFloat(3.0 + 3.0 * env)
        }
    }

    private func staticColor(index i: Int) -> Color {
        switch state {
        case .listening: return JollyTheme.listening
        case .thinking: return JollyTheme.indigo
        case .talking: return JollyTheme.talking
        case .standby: return JollyTheme.listening.opacity(0.65)
        case .idle: return JollyTheme.idleBar
        }
    }

    private func barHeight(index i: Int, time t: TimeInterval) -> CGFloat {
        let env = envelopes[i]
        let phase = t * speed + Double(i) * 0.65
        let wave = (sin(phase) + 1.0) * 0.5

        switch state {
        case .listening:
            let reactive = 0.22 + micLevel * 0.78
            return CGFloat(3.5 + (Double(maxHeight) - 4.0) * env * reactive * (0.45 + 0.55 * wave))
        case .thinking:
            let pulse = (sin(t * 4.2 + Double(i) * 0.78) + 1.0) * 0.5
            return CGFloat(3.5 + (Double(maxHeight) * 0.48) * env * pulse)
        case .talking:
            let talkWave = (sin(t * 8.6 + Double(i) * 1.08) * 0.58 + sin(t * 5.2 - Double(i) * 0.65) * 0.42 + 1.0) * 0.5
            return CGFloat(4.0 + (Double(maxHeight) - 4.5) * env * (0.28 + 0.72 * talkWave))
        case .standby:
            let gentle = (sin(t * 1.7 + Double(i) * 0.5) + 1.0) * 0.5
            return CGFloat(3.0 + 6.5 * env * gentle)
        case .idle:
            return CGFloat(3.0 + 3.8 * env * (0.35 + 0.65 * wave))
        }
    }

    private func barColor(index i: Int, time t: TimeInterval) -> Color {
        switch state {
        case .listening:
            return i == 3 ? JollyTheme.listeningAlt : JollyTheme.listening.opacity(0.75 + 0.25 * micLevel)
        case .thinking:
            return JollyTheme.indigo.opacity(0.45 + 0.55 * ((sin(t * 3.8 + Double(i) * 0.65) + 1) * 0.5))
        case .talking:
            return i == 3 ? JollyTheme.talkingAlt : JollyTheme.talking.opacity(0.85)
        case .standby:
            return JollyTheme.listening.opacity(0.42 + 0.32 * ((sin(t * 1.6 + Double(i) * 0.5) + 1) * 0.5))
        case .idle:
            return JollyTheme.idleBar
        }
    }

    private var speed: Double {
        switch state {
        case .listening: return 6.4
        case .thinking: return 4.0
        case .talking: return 8.0
        case .standby: return 1.6
        case .idle: return 1.2
        }
    }
}
