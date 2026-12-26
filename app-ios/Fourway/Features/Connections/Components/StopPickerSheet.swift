import SwiftUI

struct StopPickerSheet: View {
    let title: String
    let onSelect: (Stop) -> Void

    @Environment(\.dismiss) private var dismiss
    @FocusState private var isFocused: Bool
    @State private var query = ""
    @State private var stops: [Stop] = []
    @State private var isLoading = false
    @State private var errorMessage: String?

    private let api = FourwayAPIClient()

    var body: some View {
        VStack(spacing: 12) {
            TextField(title, text: $query)
                .textInputAutocapitalization(.words)
                .autocorrectionDisabled()
                .focused($isFocused)
                .padding()
                .frame(maxWidth: .infinity)
                .glassEffect()

            if isLoading {
                ProgressView()
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else if let errorMessage {
                ContentUnavailableView(
                    "Vyhledávání se nezdařilo",
                    systemImage: "wifi.exclamationmark",
                    description: Text(errorMessage)
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else if !query.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty && stops.isEmpty {
                ContentUnavailableView(
                    "Žádné zastávky",
                    systemImage: "mappin.slash",
                    description: Text("Takovou zastávku neznáme.")
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                List(stops) { stop in
                    Button {
                        onSelect(stop)
                        dismiss()
                    } label: {
                        VStack(alignment: .leading, spacing: 4) {
                            Text(displayName(for: stop))
                                .font(.custom("PlusJakartaSans-SemiBold", size: 16))
                                .foregroundStyle(.primary)
                            Text(locationDescription(for: stop))
                                .font(.custom("PlusJakartaSans-Medium", size: 12))
                                .foregroundStyle(.secondary)
                        }
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                }
                .listStyle(.plain)
            }
        }
        .padding()
        .presentationCompactAdaptation(.popover)
        .onAppear {
            isFocused = true
        }
        .task(id: query) {
            await searchStops(after: query)
        }
    }

    private func searchStops(after searchText: String) async {
        let trimmedQuery = searchText.trimmingCharacters(in: .whitespacesAndNewlines)
        stops = []
        errorMessage = nil

        guard !trimmedQuery.isEmpty else {
            isLoading = false
            return
        }

        isLoading = true
        defer {
            if !Task.isCancelled {
                isLoading = false
            }
        }

        do {
            try await Task.sleep(for: .milliseconds(200))
            try Task.checkCancellation()
            let results = try await api.searchStops(query: trimmedQuery, limit: 30)
            try Task.checkCancellation()
            stops = results
        } catch is CancellationError {
            return
        } catch {
            guard !Task.isCancelled else { return }
            errorMessage = "Zkontroluj připojení a zkus to znovu."
        }
    }

    private func displayName(for stop: Stop) -> String {
        displayParts(for: stop).last ?? stop.name
    }

    private func locationDescription(for stop: Stop) -> String {
        displayParts(for: stop).dropLast().joined(separator: ", ")
    }

    private func displayParts(for stop: Stop) -> [String] {
        let nameParts = stop.name
            .split(separator: ",")
            .map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
            .filter { !$0.isEmpty }

        if nameParts.count > 1 {
            return [nameParts[0], nameParts.dropFirst().joined(separator: ", ")]
        }

        let locationParts = [stop.municipality, stop.municipalityPart, stop.localityDetail]
            .compactMap { $0?.trimmingCharacters(in: .whitespacesAndNewlines) }
            .filter { !$0.isEmpty }

        var seen = Set<String>()
        return (locationParts + [stop.name])
            .filter { seen.insert($0).inserted }
    }
}
