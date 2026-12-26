import SwiftUI

/// Modern futuristic minimal dark design system for Jolly (iOS app + Dynamic Island widget).
enum JollyTheme {
    // Deep void-black canvas with restrained matte graphite surfaces
    static let canvas = Color(red: 6/255, green: 7/255, blue: 9/255)                    // #060709
    static let islandBg = Color(red: 10/255, green: 12/255, blue: 16/255).opacity(0.96)
    static let surface = Color(red: 14/255, green: 16/255, blue: 21/255)                // #0E1015
    static let surfaceHover = Color(red: 20/255, green: 23/255, blue: 31/255)           // #14171F
    static let surfacePressed = Color(red: 27/255, green: 31/255, blue: 42/255)         // #1B1F2A

    // Crisp hairline borders (no heavy glow or glass bloat)
    static let border = Color.white.opacity(0.08)
    static let borderStrong = Color.white.opacity(0.18)
    static let islandBorder = Color.white.opacity(0.11)
    static let divider = Color.white.opacity(0.07)

    // High-contrast ice-white & cool neutral ink hierarchy
    static let textPrimary = Color(red: 244/255, green: 246/255, blue: 250/255)         // #F4F6FA
    static let bodyText = Color(red: 222/255, green: 226/255, blue: 235/255)            // #DEE2EB
    static let quoteText = Color(red: 174/255, green: 182/255, blue: 196/255)           // #AEB6C4
    static let textSecondary = Color(red: 148/255, green: 158/255, blue: 174/255)       // #949EAE
    static let textMuted = Color(red: 100/255, green: 110/255, blue: 126/255)           // #646E7E

    // Restrained futuristic semantic accents
    static let accent = Color(red: 244/255, green: 246/255, blue: 250/255)              // Ice white
    static let accentDeep = Color(red: 203/255, green: 213/255, blue: 225/255)          // Cool silver
    static let accentInk = Color(red: 6/255, green: 7/255, blue: 9/255)
    static let accentSoft = Color(red: 34/255, green: 211/255, blue: 238/255).opacity(0.14)

    static let indigo = Color(red: 148/255, green: 163/255, blue: 184/255)              // #94A3B8 (thinking)
    static let listening = Color(red: 34/255, green: 211/255, blue: 238/255)            // #22D3EE (cyan)
    static let listeningAlt = Color(red: 103/255, green: 232/255, blue: 249/255)        // #67E8F9 (soft cyan)
    static let talking = Color(red: 52/255, green: 211/255, blue: 153/255)              // #34D399 (emerald)
    static let talkingAlt = Color(red: 110/255, green: 231/255, blue: 183/255)          // #6EE7B7 (mint)
    static let warning = Color(red: 251/255, green: 191/255, blue: 36/255)              // #FBBF24
    static let danger = Color(red: 248/255, green: 113/255, blue: 113/255)              // #F87171
    static let idleBar = Color(red: 148/255, green: 163/255, blue: 184/255).opacity(0.45)

    static let codeBg = Color(red: 22/255, green: 26/255, blue: 34/255)
    static let codeFg = Color(red: 236/255, green: 240/255, blue: 248/255)
    static let codeBlockBg = Color(red: 11/255, green: 13/255, blue: 18/255)
    static let codeBlockBorder = Color.white.opacity(0.08)
    static let quoteBar = Color(red: 34/255, green: 211/255, blue: 238/255).opacity(0.45)

    static let toggleTrackOff = Color(red: 30/255, green: 34/255, blue: 44/255)
    static let toggleTrackOn = listening
    static let sendDisabledBg = Color(red: 22/255, green: 25/255, blue: 32/255)
    static let sendDisabledInk = Color(red: 88/255, green: 96/255, blue: 112/255)
    static let subtleItemHover = Color.white.opacity(0.07)
    static let dangerSoft = danger.opacity(0.14)

    // Subtle matte gradients (void depth without loud neon)
    static let islandBgGradient = LinearGradient(
        stops: [
            .init(color: Color(red: 15/255, green: 18/255, blue: 24/255).opacity(0.96), location: 0.0),
            .init(color: Color(red: 10/255, green: 12/255, blue: 16/255).opacity(0.98), location: 1.0)
        ],
        startPoint: .top,
        endPoint: .bottom
    )

    static let settingsBgGradient = LinearGradient(
        colors: [
            Color(red: 9/255, green: 11/255, blue: 14/255),
            Color(red: 6/255, green: 7/255, blue: 9/255)
        ],
        startPoint: .top,
        endPoint: .bottom
    )

    static let accentGradient = LinearGradient(
        colors: [
            Color(red: 248/255, green: 250/255, blue: 252/255),
            Color(red: 226/255, green: 232/255, blue: 240/255)
        ],
        startPoint: .top,
        endPoint: .bottom
    )

    static let cyanGradient = LinearGradient(
        colors: [
            Color(red: 34/255, green: 211/255, blue: 238/255),
            Color(red: 6/255, green: 182/255, blue: 212/255)
        ],
        startPoint: .top,
        endPoint: .bottom
    )

    // Crisp single-pixel rim gradients
    static let islandRim = LinearGradient(
        colors: [Color.white.opacity(0.12), Color.white.opacity(0.05)],
        startPoint: .top,
        endPoint: .bottom
    )

    static let listeningRim = LinearGradient(
        colors: [listening.opacity(0.55), listening.opacity(0.14)],
        startPoint: .top,
        endPoint: .bottom
    )

    static let thinkingRim = LinearGradient(
        colors: [Color.white.opacity(0.24), Color.white.opacity(0.06)],
        startPoint: .top,
        endPoint: .bottom
    )

    static let talkingRim = LinearGradient(
        colors: [talking.opacity(0.55), talking.opacity(0.14)],
        startPoint: .top,
        endPoint: .bottom
    )

    static let urgentRim = LinearGradient(
        colors: [danger.opacity(0.65), danger.opacity(0.18)],
        startPoint: .top,
        endPoint: .bottom
    )

    static let springMorph = Animation.spring(response: 0.32, dampingFraction: 0.84, blendDuration: 0)
    static let quickFade = Animation.easeOut(duration: 0.16)
}

/// Minimal matte-graphite card container with crisp 1px rim.
struct ObsidianCard<Content: View>: View {
    var cornerRadius: CGFloat = 16
    var rim: LinearGradient = JollyTheme.islandRim
    var background: LinearGradient = JollyTheme.islandBgGradient
    @ViewBuilder var content: () -> Content

    var body: some View {
        content()
            .background(background, in: RoundedRectangle(cornerRadius: cornerRadius, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                    .strokeBorder(rim, lineWidth: 1)
            )
    }
}

struct JollyPrimaryButtonStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 13, weight: .semibold))
            .foregroundStyle(JollyTheme.accentInk)
            .padding(.horizontal, 15)
            .padding(.vertical, 9)
            .background(
                configuration.isPressed ? AnyShapeStyle(JollyTheme.accentDeep) : AnyShapeStyle(JollyTheme.accentGradient),
                in: RoundedRectangle(cornerRadius: 10, style: .continuous)
            )
            .scaleEffect(configuration.isPressed ? 0.98 : 1.0)
            .animation(.easeOut(duration: 0.12), value: configuration.isPressed)
    }
}

struct JollySecondaryButtonStyle: ButtonStyle {
    var tint: Color = JollyTheme.textPrimary

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 13, weight: .medium))
            .foregroundStyle(tint)
            .padding(.horizontal, 13)
            .padding(.vertical, 9)
            .background(
                configuration.isPressed ? JollyTheme.surfacePressed : JollyTheme.surface,
                in: RoundedRectangle(cornerRadius: 10, style: .continuous)
            )
            .overlay(
                RoundedRectangle(cornerRadius: 10, style: .continuous)
                    .strokeBorder(configuration.isPressed ? JollyTheme.borderStrong : JollyTheme.border, lineWidth: 1)
            )
            .scaleEffect(configuration.isPressed ? 0.98 : 1.0)
            .animation(.easeOut(duration: 0.12), value: configuration.isPressed)
    }
}
