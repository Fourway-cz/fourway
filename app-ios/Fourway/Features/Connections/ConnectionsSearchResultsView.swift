import SwiftUI

struct ConnectionsSearchParameters: Identifiable {
    let origin: Stop
    let destination: Stop
    let dateTime: Date
    let timeMode: ConnectionTimeMode

    var id: String {
        "\(origin.id)-\(destination.id)-\(dateTime.timeIntervalSince1970)"
    }
}

struct ConnectionsSearchResultsView: View {
    let parameters: ConnectionsSearchParameters

    @Environment(\.dismiss) private var dismiss
    @State private var journeys: [Journey] = []
    @State private var isLoading = true
    @State private var errorMessage: String?

    private let api = FourwayAPIClient()

    var body: some View {
        NavigationStack {
            Group {
                if isLoading {
                    ProgressView("Hledám spojení…")
                } else if let errorMessage {
                    ContentUnavailableView(
                        "Spojení se nepodařilo načíst",
                        systemImage: "wifi.exclamationmark",
                        description: Text(errorMessage)
                    )
                } else if journeys.isEmpty {
                    ContentUnavailableView(
                        "Žádná spojení",
                        systemImage: "tram",
                        description: Text("Pro zadaný čas jsme nenašli žádné spojení.")
                    )
                } else {
                    TimelineView(.periodic(from: Date(timeIntervalSince1970: 0), by: 1)) { context in
                        List(journeys, id: \.departureTime) { journey in
                            RouteCard(
                                journey: journey,
                                now: context.date,
                                originStopName: parameters.origin.name,
                                destinationStopName: parameters.destination.name
                            )
                            .listRowSeparator(.hidden)
                            .listRowBackground(Color.clear)
                            .listRowInsets(EdgeInsets(top: 8, leading: 16, bottom: 8, trailing: 16))
                        }
                        .listStyle(.plain)
                        .scrollContentBackground(.hidden)
                        .background(Color(.systemGroupedBackground))
                    }
                }
            }
            .navigationTitle("\(parameters.origin.name) – \(parameters.destination.name)")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .topBarTrailing) {
                    Button("Zavřít") { dismiss() }
                }
            }
        }
        .task {
            await loadJourneys()
        }
    }

    private func loadJourneys() async {
        isLoading = true
        defer { isLoading = false }

        do {
            let response = try await api.findJourneys(
                fromStopID: parameters.origin.id,
                toStopID: parameters.destination.id,
                departingAfter: parameters.dateTime,
                limit: 30
            )
            if parameters.timeMode == .departure {
                let earliestDeparture = max(parameters.dateTime, .now)
                journeys = response.journeys.filter {
                    $0.departureTime >= earliestDeparture
                }
            } else {
                journeys = response.journeys
            }
        } catch {
            errorMessage = error.localizedDescription
        }
    }
}
