"use client";

export default function StatusBadge({label, className}: {label: string; className: string}) {
    return (
        <div className={`flex items-center px-1.5 h-5 rounded-sm text-xs text-white ${className}`}>
            <span>{label}</span>
        </div>
    );
}