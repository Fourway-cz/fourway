"use client";

import { Suspense, useEffect, useMemo, useRef, useState } from "react";
import { useSearchParams } from "next/navigation";
import { ArrowRightIcon } from "@phosphor-icons/react";
import Map from "@/components/map";
import RouteCard from "@/components/connections/route-card";
import SearchForm from "@/components/search-form";
import { Button } from "@/components/ui/button";
import { searchJourneys, type JourneysResponse } from "@/lib/api";
import {
    journeysToRouteCards,
    nextEmptyBoundary,
    parseSearchParams,
    paginationRequest,
    selectPaginationJourneys,
    type PaginationDirection,
} from "@/lib/search-results";
import type { MapMarker } from "@/components/map/map-view";

function formatSearchError(cause: unknown): string {
    if (cause instanceof Error && "status" in cause && typeof cause.status === "number") {
        return `Vyhledávání se nepodařilo (chyba ${cause.status}).`;
    }
    return "Vyhledávání není dostupné. Zkuste to prosím znovu.";
}

function SearchResultsContent() {
    const searchParams = useSearchParams();
    const query = searchParams.toString();
    return <SearchResultsForQuery key={query} query={query} />;
}

function SearchResultsForQuery({ query }: { query: string }) {
    const parsedParams = useMemo(() => parseSearchParams(new URLSearchParams(query)), [query]);
    const [requestResult, setRequestResult] = useState<{
        query: string;
        response: JourneysResponse | null;
        error: string;
    } | null>(null);
    const [boundaries, setBoundaries] = useState<{ earlier: string; later: string } | null>(null);
    const [loadingDirection, setLoadingDirection] = useState<PaginationDirection | null>(null);
    const [paginationMessage, setPaginationMessage] = useState("");
    const [paginationError, setPaginationError] = useState("");
    const paginationController = useRef<AbortController | null>(null);

    useEffect(() => () => paginationController.current?.abort(), []);

    useEffect(() => {
        if (!parsedParams.ok) return;

        const controller = new AbortController();
        searchJourneys(
            parsedParams.fromStopId,
            parsedParams.toStopId,
            parsedParams.departureTime,
            controller.signal,
        )
            .then((journeys) => {
                if (!controller.signal.aborted) {
                    setRequestResult({ query, response: journeys, error: "" });
                    setBoundaries({
                        earlier: journeys.journeys[0]?.departure_time ?? parsedParams.departureTime,
                        later: journeys.journeys.at(-1)?.departure_time ?? parsedParams.departureTime,
                    });
                }
            })
            .catch((cause: unknown) => {
                if (!controller.signal.aborted) {
                    setRequestResult({ query, response: null, error: formatSearchError(cause) });
                }
            });

        return () => controller.abort();
    }, [parsedParams, query]);

    const currentResult = requestResult?.query === query ? requestResult : null;
    const response = parsedParams.ok ? currentResult?.response ?? null : null;
    const loading = parsedParams.ok && currentResult === null;
    const error = parsedParams.ok ? currentResult?.error ?? "" : parsedParams.error;

    async function loadMore(direction: PaginationDirection) {
        if (!parsedParams.ok || !response || !boundaries || paginationController.current) return;
        const controller = new AbortController();
        paginationController.current = controller;
        setLoadingDirection(direction);
        setPaginationMessage("");
        setPaginationError("");
        try {
            const boundary = boundaries[direction];
            const request = paginationRequest(boundary, direction);
            const result = await searchJourneys(parsedParams.fromStopId, parsedParams.toStopId, request, controller.signal);
            if (controller.signal.aborted) return;
            const added = selectPaginationJourneys(result.journeys, boundary, direction);
            setRequestResult({
                query,
                response: {
                    ...response,
                    journeys: direction === "earlier"
                        ? [...added, ...response.journeys]
                        : [...response.journeys, ...added],
                },
                error: "",
            });
            setBoundaries({ ...boundaries, [direction]: added.length
                ? (direction === "earlier" ? added[0] : added[added.length - 1]).departure_time
                : nextEmptyBoundary(request, direction) });
            if (!added.length) setPaginationMessage("V tomto období jsme další spojení nenašli. Zkuste hledat dál.");
        } catch (cause) {
            if (!controller.signal.aborted) setPaginationError(formatSearchError(cause));
        } finally {
            if (!controller.signal.aborted) {
                paginationController.current = null;
                setLoadingDirection(null);
            }
        }
    }

    const cards = useMemo(
        () => response ? journeysToRouteCards(response, new Date()) : [],
        [response],
    );
    const markers: MapMarker[] = response
        ? [response.from_stop, response.to_stop].flatMap((stop, index) => {
            const { latitude, longitude } = stop;
            if (latitude === null || longitude === null || !Number.isFinite(latitude) || !Number.isFinite(longitude)) {
                return [];
            }
            return [{
                id: `${stop.id}-${index}`,
                position: [latitude, longitude],
                label: stop.name,
            }];
        })
        : [];

    return (
        <main className="min-h-dvh flex flex-col lg:flex-row">
            <section className="w-full lg:w-1/3 lg:h-dvh lg:overflow-y-auto">
                {!loading && (
                    <div className="p-5 border-b">
                        <SearchForm
                            key={query}
                            initialOrigin={response?.from_stop ?? null}
                            initialDestination={response?.to_stop ?? null}
                            initialDateTime={parsedParams.ok ? parsedParams.departureTime.slice(0, 16) : undefined}
                            compact
                        />
                    </div>
                )}
                <div className="flex flex-col gap-5 p-5">
                    {loading && <p role="status">Hledám spojení…</p>}
                    {!loading && error && <p role="alert" className="text-sm text-destructive">{error}</p>}
                    {!loading && !error && response?.journeys.length === 0 && (
                        <p role="status">Pro zadané zastávky a čas jsme nenašli žádné spojení.</p>
                    )}
                    {response && <Button variant="outline" disabled={!!loadingDirection} onClick={() => loadMore("earlier")}>
                        {loadingDirection === "earlier" ? "Hledám spojení…" : "Dřívější spoje"}
                    </Button>}
                    {!loading && !error && cards.map((card) => (
                        <RouteCard
                            key={card.id}
                            {...card}
                        />
                    ))}
                    {response && <Button variant="outline" disabled={!!loadingDirection} onClick={() => loadMore("later")}>
                        {loadingDirection === "later" ? "Hledám spojení…" : "Pozdější spoje"}
                    </Button>}
                    {paginationMessage && <p role="status">{paginationMessage}</p>}
                    {paginationError && <p role="alert" className="text-sm text-destructive">{paginationError}</p>}
                </div>
            </section>
            <div className="h-[42vh] min-h-64 w-full lg:h-dvh lg:w-2/3">
                <Map
                    interactive
                    zoom={14}
                    showLabels
                    markers={markers}
                    center={markers[0]?.position}
                />
            </div>
        </main>
    );
}

export default function SearchResults() {
    return (
        <Suspense fallback={<main className="p-5" role="status">Načítám vyhledávání…</main>}>
            <SearchResultsContent />
        </Suspense>
    );
}