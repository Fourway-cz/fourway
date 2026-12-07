export const connectionVariants = {
    ceskedrahy: {
        icon: "/icons/ceskedrahy.svg",
        iconClassName: "bg-blue-900",
        iconPadding: "p-[6px]",
        iconPaddingLeft: "pl-[1px]",
        labelClassName: "border-blue-900 text-blue-900",
        lineClassName: "text-blue-900",
    },
    metro: {
        icon: "/icons/metro.svg",
        iconClassName: "bg-red-700",
        iconPadding: "p-[6px]",
        iconPaddingLeft: "pl-0",
        labelClassName: "border-red-700 text-red-700",
        lineClassName: "text-red-700",
    },
    train: {
        icon: "/icons/train.svg",
        iconClassName: "bg-black",
        iconPadding: "p-[8px]",
        iconPaddingLeft: "pl-0",
        labelClassName: "border-black text-black",
        lineClassName: "text-black",
    },
    generic: {
        icon: "/icons/bus.svg",
        iconClassName: "bg-black",
        iconPadding: "p-[8px]",
        iconPaddingLeft: "pl-0",
        labelClassName: "border-black text-black",
        lineClassName: "text-black",
    }
} as const;

export type ConnectionVariant = keyof typeof connectionVariants;