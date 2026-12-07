"use client";

import { useEffect, useId } from "react";
import {MapContainer, TileLayer, CircleMarker, Tooltip, Polyline, useMap, Pane} from "react-leaflet";
import L from "leaflet";
import "leaflet/dist/leaflet.css";

const apiKey = process.env.NEXT_PUBLIC_CARTO_API_KEY;

export interface MapMarker {
    id: string | number;
    position: [number, number];
    label?: string;
}

export interface MapProps {
    center?: [number, number];
    zoom?: number;
    interactive?: boolean;
    showLabels?: boolean;
    markers?: MapMarker[];
    route?: [number, number][];
    className?: string;
}

function MapUpdater({ center, zoom, route }: Pick<MapProps, "center" | "zoom" | "route">) {
    const map = useMap();

    useEffect(() => {
        if (route && route.length > 1) {
            const bounds = L.latLngBounds(route);
            map.fitBounds(bounds, { padding: [50, 50] });
        } else if (center) {
            map.setView(center, zoom ?? map.getZoom());
        }
    }, [center, zoom, route, map]);

    return null;
}

export default function MapView({
                                    center = [50.0755, 14.4378],
                                    zoom = 13,
                                    interactive = true,
                                    showLabels = true,
                                    markers = [],
                                    route,
                                    className = "h-full w-full",
                                }: MapProps) {
    const mapInstanceId = useId();
    const mapStyle = showLabels ? "light_all" : "light_nolabels";

    return (
        <MapContainer
            key={mapInstanceId}
            center={center}
            zoom={zoom}
            zoomControl={interactive}
            scrollWheelZoom={interactive}
            dragging={interactive}
            doubleClickZoom={interactive}
            touchZoom={interactive}
            attributionControl={interactive}
            className={className}
        >
            <TileLayer
                attribution='&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> &copy; <a href="https://carto.com/attributions">CARTO</a>'
                url={`https://basemaps.cartocdn.com/${mapStyle}/{z}/{x}/{y}{r}.png?key=${apiKey}`}
            />

            <MapUpdater center={center} zoom={zoom} route={route} />

            {route && route.length > 1 && (
                <Polyline positions={route} pathOptions={{ color: "#2563eb", weight: 5 }} />
            )}

            <Pane name="markers-pane" style={{ zIndex: 450 }}>
                {markers.map((marker) => (
                    <CircleMarker
                        key={marker.id}
                        center={marker.position}
                        radius={8}
                        pathOptions={{ color: "#2563eb", fillColor: "#fff", fillOpacity: 1, weight: 4 }}
                    >
                        {showLabels && marker.label && <Tooltip permanent>{marker.label}</Tooltip>}
                    </CircleMarker>
                ))}
            </Pane>
        </MapContainer>
    );
}