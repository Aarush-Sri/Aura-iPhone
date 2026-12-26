import SwiftUI

/// Exact SwiftUI port of the desktop `UiTheme.cs` matte obsidian Dynamic Island design system.
enum JollyTheme {
    // Core obsidian Dynamic Island dark palette (matte black, zero garish glow)
    static let canvas = Color(red: 10/255, green: 10/255, blue: 12/255)                 // #0A0A0C
    static let islandBg = Color(red: 8/255, green: 8/255, blue: 10/255).opacity(0.97)
    static let surface = Color(red: 20/255, green: 20/255, blue: 23/255)                // #141417
    static let surfaceHover = Color(red: 30/255, green: 30/255, blue: 34/255)           // #1E1E22
    static let surfacePressed = Color(red: 39/255, green: 39/255, blue: 44/255)         // #27272C

    static let border = Color.white.opacity(26/255)                                     // #FFFFFF1A
    static let borderStrong = Color.white.opacity(52/255)                               // #FFFFFF34
    static let islandBorder = Color.white.opacity(34/255)                               // #FFFFFF22
    static let divider = Color.white.opacity(22/255)

    // Crisp high-contrast ink hierarchy on dark obsidian
    static let textPrimary = Color(red: 245/255, green: 245/255, blue: 247/255)         // #F5F5F7
    static let bodyText = Color(red: 229/255, green: 229/255, blue: 234/255)            // #E5E5EA
    static let quoteText = Color(red: 199/255, green: 199/255, blue: 204/255)           // #C7C7CC
    static let textSecondary = Color(red: 174/255, green: 174/255, blue: 178/255)       // #AEAEB2
    static let textMuted = Color(red: 142/255, green: 142/255, blue: 147/255)           // #8E8E93

    // Restrained Apple dark-mode semantic accents
    static let accent = Color(red: 245/255, green: 245/255, blue: 247/255)              // #F5F5F7
    static let accentDeep = Color(red: 212/255, green: 212/255, blue: 216/255)          // #D4D4D8
    static let accentInk = Color(red: 9/255, green: 9/255, blue: 11/255)                // #09090B
    static let accentSoft = Color.white.opacity(20/255)

    static let indigo = Color(red: 161/255, green: 161/255, blue: 170/255)              // Muted zinc (thinking base)
    static let listening = Color(red: 255/255, green: 159/255, blue: 10/255)            // #FF9F0A
    static let listeningAlt = Color(red: 255/255, green: 105/255, blue: 55/255)         // Warm coral shift
    static let talking = Color(red: 48/255, green: 209/255, blue: 88/255)               // #30D158
    static let talkingAlt = Color(red: 100/255, green: 226/255, blue: 132/255)          // Soft mint shift
    static let warning = Color(red: 255/255, green: 214/255, blue: 10/255)              // #FFD60A
    static let danger = Color(red: 255/255, green: 69/255, blue: 58/255)                // #FF453A
    static let idleBar = Color(red: 212/255, green: 212/255, blue: 216/255).opacity(145/255)

    static let codeBg = Color(red: 34/255, green: 34/255, blue: 40/255)
    static let codeFg = Color(red: 242/255, green: 242/255, blue: 247/255)
    static let codeBlockBg = Color(red: 18/255, green: 18/255, blue: 22/255)
    static let codeBlockBorder = Color.white.opacity(24/255)
    static let quoteBar = Color.white.opacity(58/255)

    static let toggleTrackOff = Color(red: 44/255, green: 44/255, blue: 46/255)         // #2C2C2E
    static let toggleTrackOn = talking
    static let sendDisabledBg = Color(red: 34/255, green: 34/255, blue: 38/255)
    static let sendDisabledInk = Color(red: 120/255, green: 120/255, blue: 126/255)
    static let subtleItemHover = Color.white.opacity(22/255)
    static let dangerSoft = danger.opacity(0.14)

    // Signature matte obsidian vertical gradients
    static let islandBgGradient = LinearGradient(
        stops: [
            .init(color: Color(red: 16/255, green: 16/255, blue: 19/255).opacity(0.99), location: 0.0),
            .init(color: Color(red: 8/255, green: 8/255, blue: 10/255).opacity(0.99), location: 0.55),
            .init(color: Color(red: 5/255, green: 5/255, blue: 7/255), location: 1.0)
        ],
        startPoint: .top,
        endPoint: .bottom
    )

    static let settingsBgGradient = LinearGradient(
        colors: [
            Color(red: 18/255, green: 18/255, blue: 21/255),
            Color(red: 12/255, green: 12/255, blue: 14/255)
        ],
        startPoint: .top,
        endPoint: .bottom
    )

    static let accentGradient = LinearGradient(
        colors: [
            Color(red: 248/255, green: 248/255, blue: 250/255),
            Color(red: 232/255, green: 232/255, blue: 236/255)
        ],
        startPoint: .top,
        endPoint: .bottom
    )

    // Specular single-pixel inner rims matching desktop MainWindow.cs
    static let islandRim = LinearGradient(
        stops: [
            .init(color: Color.white.opacity(36/255), location: 0.0),
            .init(color: Color.white.opacity(14/255), location: 0.55),
            .init(color: Color.white.opacity(18/255), location: 1.0)
        ],
        startPoint: .top,
        endPoint: .bottom
    )

    static let listeningRim = LinearGradient(
        colors: [listening.opacity(85/255), listening.opacity(28/255)],
        startPoint: .top,
        endPoint: .bottom
    )

    static let thinkingRim = LinearGradient(
        colors: [Color.white.opacity(48/255), Color.white.opacity(18/255)],
        startPoint: .top,
        endPoint: .bottom
    )

    static let talkingRim = LinearGradient(
        colors: [talking.opacity(80/255), talking.opacity(28/255)],
        startPoint: .top,
        endPoint: .bottom
    )

    static let urgentRim = LinearGradient(
        colors: [danger.opacity(95/255), danger.opacity(30/255)],
        startPoint: .top,
        endPoint: .bottom
    )

    static let springMorph = Animation.spring(response: 0.34, dampingFraction: 0.80, blendDuration: 0)
    static let quickFade = Animation.easeOut(duration: 0.16)
}

/// Reusable matte-obsidian Dynamic Island container matching desktop inner hairline rim.
struct ObsidianCard<Content: View>: View {
    var cornerRadius: CGFloat = 14
    var rim: LinearGradient = JollyTheme.islandRim
    var background: LinearGradient = JollyTheme.islandBgGradient
    @ViewBuilder var content: () -> Content

    var body: some View {
        content()
            .background(background, in: RoundedRectangle(cornerRadius: cornerRadius, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: max(1, cornerRadius - 1), style: .continuous)
                    .strokeBorder(rim, lineWidth: 1)
                    .padding(1)
            )
            .overlay(
                RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                    .strokeBorder(Color.black.opacity(0.45), lineWidth: 1)
            )
            .shadow(color: .black.opacity(0.35), radius: 18, x: 0, y: 10)
    }
}

struct JollyPrimaryButtonStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 13.5, weight: .semibold))
            .foregroundStyle(JollyTheme.accentInk)
            .padding(.horizontal, 16)
            .padding(.vertical, 10)
            .background(
                configuration.isPressed ? AnyShapeStyle(JollyTheme.accentDeep) : AnyShapeStyle(JollyTheme.accentGradient),
                in: RoundedRectangle(cornerRadius: 10, style: .continuous)
            )
            .scaleEffect(configuration.isPressed ? 0.985 : 1.0)
            .animation(.easeOut(duration: 0.12), value: configuration.isPressed)
    }
}

struct JollySecondaryButtonStyle: ButtonStyle {
    var tint: Color = JollyTheme.textPrimary

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 13.5, weight: .medium))
            .foregroundStyle(tint)
            .padding(.horizontal, 14)
            .padding(.vertical, 10)
            .background(
                configuration.isPressed ? JollyTheme.surfacePressed : JollyTheme.surface,
                in: RoundedRectangle(cornerRadius: 10, style: .continuous)
            )
            .overlay(
                RoundedRectangle(cornerRadius: 10, style: .continuous)
                    .strokeBorder(configuration.isPressed ? JollyTheme.borderStrong : JollyTheme.border, lineWidth: 1)
            )
            .scaleEffect(configuration.isPressed ? 0.985 : 1.0)
            .animation(.easeOut(duration: 0.12), value: configuration.isPressed)
    }
}
