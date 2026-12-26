import SwiftUI

enum AppTab: Hashable {
    case connections
    case map
    case trips
    case profile
}

struct MainTabView: View {
    @State private var selectedTab: AppTab = .connections

    var body: some View {
        TabView(selection: $selectedTab) {
            NavigationStack {
                ConnectionsView()
            }
            .topAligned()
                .tabItem {
                    Image("ph-magnifying-glass-bold")
                }
                .accessibilityLabel("Spojení")
                .tag(AppTab.connections)

            MapView()
                .topAligned()
                .tabItem {
                    Image("ph-map-pin-area-bold")
                }
                .accessibilityLabel("Mapa")
                .tag(AppTab.map)

            TripsView()
                .topAligned()
                .tabItem {
                    Image("ph-ticket-bold")
                }
                .accessibilityLabel("Cesty")
                .tag(AppTab.trips)

            ProfileView()
                .topAligned()
                .tabItem {
                    Image("ph-user-bold")
                }
                .accessibilityLabel("Profil")
                .tag(AppTab.profile)
        }
        .font(.custom("PlusJakartaSans-Medium", size: 16, relativeTo: .body))
    }
}

private extension View {
    func topAligned() -> some View {
        self.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
    }
}

#Preview {
    MainTabView()
}
