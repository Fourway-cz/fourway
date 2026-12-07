"use client";
import Image from "next/image"
import {connectionVariants, type ConnectionVariant} from "@/components/connections/connection-variants";

type ConnectionBadgeProps = {
    variant: ConnectionVariant;
    label: string;
};

export default function ConnectionBadge({variant, label}: ConnectionBadgeProps) {
    const {icon, iconClassName, iconPadding, iconPaddingLeft, labelClassName} = connectionVariants[variant];

    return (
        <div className="flex items-center">
            <div className={`h-8 w-8 flex items-center justify-center rounded-l-sm ${iconClassName} ${iconPadding}`}>
                {icon ? <Image src={icon} height="100" width="100" className={iconPaddingLeft} alt=""/> : <span className="text-white" aria-hidden="true">↔</span>}
            </div>
            <div className={`border-t-[2.5px] border-r-[2.5px] border-b-[2.5px] h-8 rounded-r-sm items-center flex p-2 ${labelClassName}`}>
                <span className="font-bold">{label}</span>
            </div>
        </div>
    );
}