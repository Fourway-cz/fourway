import Foundation

struct FourwayAPIClient {
    static let liveBaseURL = URL(string: "https://api.fourway.cz")!

    let baseURL: URL
    private let session: URLSession

    init(baseURL: URL = FourwayAPIClient.liveBaseURL, session: URLSession = .shared) {
        self.baseURL = baseURL
        self.session = session
    }

    func searchStops(query: String? = nil, limit: Int? = nil) async throws -> [Stop] {
        var items: [URLQueryItem] = []
        if let query, !query.isEmpty {
            items.append(URLQueryItem(name: "search", value: query))
        }
        if let limit {
            items.append(URLQueryItem(name: "limit", value: String(limit)))
        }
        return try await get(path: "/v1/stops", queryItems: items)
    }

    func findJourneys(
        fromStopID: UUID,
        toStopID: UUID,
        departingAfter: Date,
        limit: Int? = nil
    ) async throws -> GetJourneysResponse {
        var items = [
            URLQueryItem(name: "fromStopId", value: fromStopID.uuidString),
            URLQueryItem(name: "toStopId", value: toStopID.uuidString),
            URLQueryItem(name: "departureTime", value: Self.formatDate(departingAfter))
        ]
        if let limit {
            items.append(URLQueryItem(name: "limit", value: String(limit)))
        }
        return try await get(path: "/v1/journeys", queryItems: items)
    }

    func getDepartures(
        at stopID: UUID,
        departingAfter: Date,
        limit: Int? = nil
    ) async throws -> GetDeparturesResponse {
        var items = [
            URLQueryItem(name: "stopId", value: stopID.uuidString),
            URLQueryItem(name: "departureTime", value: Self.formatDate(departingAfter))
        ]
        if let limit {
            items.append(URLQueryItem(name: "limit", value: String(limit)))
        }
        return try await get(path: "/v1/departures", queryItems: items)
    }

    func checkHealth() async throws -> HealthCheckResponse {
        try await get(path: "/v1/health")
    }

    private func get<Response: Decodable>(
        path: String,
        queryItems: [URLQueryItem] = []
    ) async throws -> Response {
        guard var components = URLComponents(url: baseURL, resolvingAgainstBaseURL: false) else {
            throw FourwayAPIError.invalidURL
        }
        components.path = path
        components.queryItems = queryItems.isEmpty ? nil : queryItems
        guard let url = components.url else {
            throw FourwayAPIError.invalidURL
        }

        var request = URLRequest(url: url)
        request.httpMethod = "GET"
        request.setValue("application/json", forHTTPHeaderField: "Accept")

        let data: Data
        let response: URLResponse
        do {
            (data, response) = try await session.data(for: request)
        } catch {
            throw FourwayAPIError.transport(error)
        }

        guard let httpResponse = response as? HTTPURLResponse else {
            throw FourwayAPIError.invalidResponse
        }
        guard (200..<300).contains(httpResponse.statusCode) else {
            let apiMessage = try? JSONDecoder().decode(ErrorResponse.self, from: data).error
            throw FourwayAPIError.httpStatus(
                httpResponse.statusCode,
                message: apiMessage ?? HTTPURLResponse.localizedString(forStatusCode: httpResponse.statusCode)
            )
        }

        do {
            let decoder = JSONDecoder()
            decoder.keyDecodingStrategy = .convertFromSnakeCase
            decoder.dateDecodingStrategy = .custom { decoder in
                let container = try decoder.singleValueContainer()
                let value = try container.decode(String.self)
                guard let date = Self.parseDate(value) else {
                    throw DecodingError.dataCorruptedError(
                        in: container,
                        debugDescription: "Unsupported date-time value: \(value)"
                    )
                }
                return date
            }
            return try decoder.decode(Response.self, from: data)
        } catch let error as DecodingError {
            throw FourwayAPIError.decoding(error)
        }
    }

    private static func formatDate(_ date: Date) -> String {
        let formatter = ISO8601DateFormatter()
        formatter.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return formatter.string(from: date)
    }

    private static func parseDate(_ value: String) -> Date? {
        for options: ISO8601DateFormatter.Options in [
            [.withInternetDateTime, .withFractionalSeconds],
            [.withInternetDateTime]
        ] {
            let formatter = ISO8601DateFormatter()
            formatter.formatOptions = options
            if let date = formatter.date(from: value) {
                return date
            }
        }

        // Some date-time serializers omit the UTC offset even though the API
        // schema declares an ISO date-time. Interpret those values locally.
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.calendar = Calendar(identifier: .gregorian)
        formatter.timeZone = .current
        for format in ["yyyy-MM-dd'T'HH:mm:ss.SSSSSSS", "yyyy-MM-dd'T'HH:mm:ss.SSS", "yyyy-MM-dd'T'HH:mm:ss"] {
            formatter.dateFormat = format
            if let date = formatter.date(from: value) {
                return date
            }
        }
        return nil
    }
}

enum FourwayAPIError: Error, LocalizedError {
    case invalidURL
    case invalidResponse
    case transport(Error)
    case httpStatus(Int, message: String)
    case decoding(DecodingError)

    var errorDescription: String? {
        switch self {
        case .invalidURL:
            return "Adresa požadavku na API není platná."
        case .invalidResponse:
            return "API vrátilo neplatnou odpověď."
        case .transport(let error):
            return "Nepodařilo se spojit s API: \(error.localizedDescription)"
        case .httpStatus(let status, let message):
            return "API vrátilo chybu HTTP \(status): \(message)"
        case .decoding(let error):
            return "Odpověď API nelze dekódovat (\(Self.decodingLocation(error))): \(Self.decodingReason(error))"
        }
    }

    private static func decodingLocation(_ error: DecodingError) -> String {
        let codingPath: [CodingKey]
        switch error {
        case .typeMismatch(_, let context),
             .valueNotFound(_, let context),
             .keyNotFound(_, let context),
             .dataCorrupted(let context):
            codingPath = context.codingPath + {
                if case .keyNotFound(let key, _) = error { return [key] }
                return []
            }()
        @unknown default:
            return "neznámé pole"
        }

        let path = codingPath.map(\.stringValue).joined(separator: ".")
        return path.isEmpty ? "kořen odpovědi" : path
    }

    private static func decodingReason(_ error: DecodingError) -> String {
        switch error {
        case .typeMismatch(let type, let context):
            return "očekáváno \(type), \(context.debugDescription)"
        case .valueNotFound(let type, let context):
            return "chybí hodnota \(type), \(context.debugDescription)"
        case .keyNotFound(let key, let context):
            return "chybí klíč \(key.stringValue), \(context.debugDescription)"
        case .dataCorrupted(let context):
            return context.debugDescription
        @unknown default:
            return error.localizedDescription
        }
    }
}

struct ErrorResponse: Decodable {
    let error: String
}

struct Stop: Decodable, Identifiable {
    let id: UUID
    let name: String
    let municipality: String
    let municipalityPart: String?
    let localityDetail: String?
    let hasPlatform: Bool
    let wheelchairAccessible: Bool
    let hasShelter: Bool
    let hasInfoBoard: Bool
    let hasLighting: Bool
    let latitude: Double?
    let longitude: Double?
}

struct GetJourneysResponse: Decodable {
    let fromStop: Stop
    let toStop: Stop
    let journeys: [Journey]
}

struct Journey: Decodable {
    let departureTime: Date
    let arrivalTime: Date
    let duration: String
    let legs: [JourneyLeg]
}

enum VehicleMode: String, Codable, Hashable {
    case bus
    case trolleybus
    case tram
    case train
    case metro
    case cableCar
    case ferry
    case unknown

    init(from decoder: Decoder) throws {
        let container = try decoder.singleValueContainer()
        let value = try container.decode(String.self)
        let normalized = value
            .trimmingCharacters(in: .whitespacesAndNewlines)
            .replacingOccurrences(of: "_", with: "")
            .replacingOccurrences(of: "-", with: "")
            .lowercased()

        switch normalized {
        case "bus", "a": self = .bus
        case "trolleybus", "trolley", "t": self = .trolleybus
        case "tram", "e": self = .tram
        case "train", "v": self = .train
        case "metro", "m": self = .metro
        case "cablecar", "l": self = .cableCar
        case "ferry", "p": self = .ferry
        default: self = .unknown
        }
    }

    func encode(to encoder: Encoder) throws {
        var container = encoder.singleValueContainer()
        try container.encode(rawValue)
    }
}

struct JourneyLeg: Decodable {
    let routeNumber: String
    let licenseNumber: String
    let publicNumber: String?
    let routeName: String
    let departureTime: Date
    let arrivalTime: Date
    let duration: String
    let stops: [JourneyLegStop]
    let vehicleMode: VehicleMode?
}

struct JourneyLegStop: Decodable {
    let stop: Stop
    let stopSequence: Int
    let stopKind: StopKind
    let platformCode: String?
    let arrivalTime: Date?
    let departureTime: Date?
}

enum StopKind: String, Decodable {
    case stops
    case passesThrough
}

struct GetDeparturesResponse: Decodable {
    let stop: Stop
    let departures: [Departure]
}

struct Departure: Decodable {
    let departureTime: Date
    let routeNumber: String
    let licenseNumber: String
    let publicNumber: String?
    let routeName: String
    let tripNumber: Int
    let direction: TripDirection
    let platformCode: String?
    let destination: Stop
    let vehicleMode: VehicleMode?
}

enum TripDirection: String, Decodable {
    case odd
    case even
}

struct HealthCheckResponse: Decodable {
    let status: String
}
