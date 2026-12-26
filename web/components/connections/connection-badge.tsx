"use client";
import Image from "next/image"
import {CableCar} from "@phosphor-icons/react";
import {connectionVariants, type ConnectionVariant} from "@/components/connections/connection-variants";
import type {VehicleMode} from "@/lib/api";

type ConnectionBadgeProps = {
    variant: ConnectionVariant;
    vehicleMode?: VehicleMode;
    label: string;
};

const vehicleIcons: Partial<Record<VehicleMode, string>> = {
    bus: "/icons/bus.svg",
    trolleybus: "/icons/trolley.svg",
    tram: "/icons/tram.svg",
    train: "/icons/train.svg",
    metro: "/icons/metro.svg",
    ferry: "/icons/ferry.svg",
};

export default function ConnectionBadge({variant, vehicleMode, label}: ConnectionBadgeProps) {
    const {icon, iconClassName, iconPadding, iconPaddingLeft, labelClassName} = connectionVariants[variant];
    const vehicleIcon = vehicleMode ? vehicleIcons[vehicleMode] : undefined;

    return (
        <div className="flex items-center">
            <div className={`h-8 w-8 flex items-center justify-center rounded-l-sm ${iconClassName} ${iconPadding}`}>
                {vehicleIcon
                    ? <Image src={vehicleIcon} height="100" width="100" className={iconPaddingLeft} alt=""/>
                    : vehicleMode === "cableCar"
                        ? <CableCar size={18} weight="bold" className="text-white" aria-hidden="true"/>
                        : icon
                            ? <Image src={icon} height="100" width="100" className={iconPaddingLeft} alt=""/>
                            : <span className="text-white" aria-hidden="true">↔</span>}
            </div>
            <div className={`border-t-[2.5px] border-r-[2.5px] border-b-[2.5px] h-8 rounded-r-sm items-center flex p-2 ${labelClassName}`}>
                <span className="font-bold">{label}</span>
            </div>
        </div>
    );
}