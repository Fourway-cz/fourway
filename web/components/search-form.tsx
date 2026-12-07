"use client";

import React from "react";
import { useRouter } from "next/navigation";
import { ArrowsDownUpIcon, CaretLeftIcon, CaretRightIcon, MagnifyingGlassIcon, SlidersHorizontalIcon } from "@phosphor-icons/react";
import { Calendar } from "@/components/ui/calendar";
import { Button } from "@/components/ui/button";
import { InputGroupAddon, InputGroupButton } from "@/components/ui/input-group";
import { searchStops, type StopResponse } from "@/lib/api";
import { matchesStop, scheduleStopSearch, searchStopsCached } from "@/lib/stop-search";
import {
    Popover,
    PopoverContent,
    PopoverTrigger,
} from "@/components/ui/popover";
import {
    Dialog,
    DialogClose,
    DialogContent,
    DialogFooter,
    DialogHeader,
    DialogTitle,
    DialogTrigger,
} from "@/components/ui/dialog"
import {
    Combobox,
    ComboboxContent,
    ComboboxEmpty,
    ComboboxInput,
    ComboboxItem,
    ComboboxList,
} from "@/components/ui/combobox";

const COMBOBOX_INPUT_CLASS = "w-full h-12 !text-base [&_input]:!text-base font-medium";
const COMBOBOX_ITEM_CLASS = "!text-base py-2.5 px-3 cursor-pointer";

function formatStopError(cause: unknown): string {
    if (cause instanceof Error && "status" in cause && typeof cause.status === "number") {
        return `Chyba (${cause.status})`;
    }
    return "Chyba";
}

function mergeStops(currentStops: StopResponse[], newStops: StopResponse[]): StopResponse[] {
    const stopsById = new Map(currentStops.map((stop) => [stop.id, stop]));
    newStops.forEach((stop) => stopsById.set(stop.id, stop));
    return Array.from(stopsById.values());
}

function StopPicker({
    value,
    onChange,
    placeholder,
    stops,
    loading,
    loadError,
    onSearch,
    onResults,
    onSwap,
    onEmptySelection,
}: {
    value: StopResponse | null;
    onChange: (stop: StopResponse | null) => void;
    placeholder: string;
    stops: StopResponse[];
    loading: boolean;
    loadError: string;
    onSearch: (query: string) => Promise<StopResponse[]>;
    onResults: (stops: StopResponse[]) => void;
    onSwap?: () => void;
    onEmptySelection: () => void;
}) {
    const [query, setQuery] = React.useState("");
    const [isOpen, setIsOpen] = React.useState(false);
    const [searchQuery, setSearchQuery] = React.useState("");
    const [isSearching, setIsSearching] = React.useState(false);
    const [searchError, setSearchError] = React.useState("");
    const canOpenRef = React.useRef(false);

    const filteredStops = stops.filter((stop) =>
        matchesStop(
            `${stop.name} ${stop.municipality} ${stop.municipality_part ?? ""} ${stop.locality_detail ?? ""}`,
            query,
        ),
    );

    React.useEffect(() => {
        const trimmedQuery = searchQuery.trim();
        if (!trimmedQuery) return;

        return scheduleStopSearch(trimmedQuery, onSearch, {
            onStart: () => setIsSearching(true),
            onSuccess: onResults,
            onError: (cause) => {
                setSearchError(formatStopError(cause));
            },
            onSettled: () => setIsSearching(false),
        });
    }, [onResults, onSearch, searchQuery]);

    return (
        <div>
            <Combobox
                items={filteredStops}
                filter={null}
                open={isOpen}
                openOnInputClick={false}
                onOpenChange={(nextOpen) => {
                    if (!nextOpen || canOpenRef.current) setIsOpen(nextOpen);
                }}
                value={value}
                itemToStringLabel={(stop) => stop.name}
                itemToStringValue={(stop) => stop.id}
                isItemEqualToValue={(stop, selected) => stop.id === selected.id}
                onValueChange={onChange}
                onInputValueChange={(inputValue, eventDetails) => {
                    setQuery(inputValue);
                    if (eventDetails.reason === "item-press" || eventDetails.reason === "none") {
                        canOpenRef.current = false;
                        setIsOpen(false);
                        setSearchQuery("");
                        setIsSearching(false);
                    } else {
                        canOpenRef.current = Boolean(inputValue.trim());
                        setIsOpen(canOpenRef.current);
                        setSearchQuery(inputValue);
                        setIsSearching(Boolean(inputValue.trim()));
                        setSearchError("");
                    }
                    if (value && inputValue !== value.name && eventDetails.reason !== "item-press" && eventDetails.reason !== "none") {
                        onChange(null);
                    }
                }}
            >
                <ComboboxInput
                    className={COMBOBOX_INPUT_CLASS}
                    placeholder={placeholder}
                    showTrigger={false}
                    showClear
                    onKeyDown={(event) => {
                        if (event.key === "Enter" && isOpen && !event.nativeEvent.isComposing) {
                            event.preventDefault();
                            if (!event.currentTarget.hasAttribute("aria-activedescendant")) onEmptySelection();
                        }
                    }}
                >
                    {onSwap && (
                        <InputGroupAddon align="inline-end">
                            <InputGroupButton type="button" size="icon-xs" variant="ghost" onClick={onSwap} aria-label="Prohodit odkud a kam">
                                <ArrowsDownUpIcon />
                            </InputGroupButton>
                        </InputGroupAddon>
                    )}
                </ComboboxInput>
                <ComboboxContent>
                    <ComboboxEmpty className="py-3 text-base text-center text-muted-foreground">
                        {searchError || loadError ? null : loading || isSearching ? "Načítání" : "Nenalezeno"}
                    </ComboboxEmpty>
                    <ComboboxList>
                        {(stop) => (
                            <ComboboxItem key={stop.id} value={stop} className={COMBOBOX_ITEM_CLASS}>
                                {stop.name}
                            </ComboboxItem>
                        )}
                    </ComboboxList>
                </ComboboxContent>
            </Combobox>
            {(searchError || loadError) && (
                <p role="alert" className="mt-1 text-sm text-destructive">
                    {searchError || loadError}
                </p>
            )}
        </div>
    );
}

function addDays(date: Date, days: number): Date {
    const next = new Date(date);
    next.setDate(next.getDate() + days);
    return next;
}

function shiftQuarter(date: Date, direction: 1 | -1): Date {
    const next = new Date(date);
    next.setSeconds(0, 0);
    const mins = next.getMinutes();
    const remainder = mins % 15;

    if (direction === 1) {
        const diff = remainder === 0 ? 15 : 15 - remainder;
        next.setMinutes(mins + diff);
    } else {
        const diff = remainder === 0 ? 15 : remainder;
        next.setMinutes(mins - diff);
    }
    return next;
}

function formatTime(date: Date): string {
    return `${date.getHours().toString().padStart(2, "0")}:${date
        .getMinutes()
        .toString()
        .padStart(2, "0")}`;
}

function parseTimeInput(value: string): { hours: number; minutes: number } | null {
    const digits = value.replace(/\D/g, "");
    let hours: number;
    let minutes: number;

    if (digits.length === 4) {
        hours = Number(digits.slice(0, 2));
        minutes = Number(digits.slice(2, 4));
    } else if (digits.length === 3) {
        hours = Number(digits.slice(0, 1));
        minutes = Number(digits.slice(1, 3));
    } else if (digits.length === 1 || digits.length === 2) {
        hours = Number(digits);
        minutes = 0;
    } else {
        return null;
    }

    return hours <= 23 && minutes <= 59 ? { hours, minutes } : null;
}

export default function SearchForm({
    initialOrigin = null,
    initialDestination = null,
    initialDateTime,
    compact = false,
}: {
    initialOrigin?: StopResponse | null;
    initialDestination?: StopResponse | null;
    initialDateTime?: string;
    compact?: boolean;
}) {
    const router = useRouter();
    const [dateTime, setDateTime] = React.useState<Date | undefined>();
    const [currentMonth, setCurrentMonth] = React.useState<Date>();
    const [timeInput, setTimeInput] = React.useState<string>("");
    const [origin, setOrigin] = React.useState<StopResponse | null>(initialOrigin);
    const [destination, setDestination] = React.useState<StopResponse | null>(initialDestination);
    const [searchError, setSearchError] = React.useState("");
    const [stops, setStops] = React.useState<StopResponse[]>(() =>
        [initialOrigin, initialDestination].filter((stop): stop is StopResponse => stop !== null),
    );
    const [isLoadingStops, setIsLoadingStops] = React.useState(true);
    const [stopsLoadError, setStopsLoadError] = React.useState("");

    const loadStops = React.useCallback(async (query: string) => {
        return searchStopsCached(query, searchStops);
    }, []);

    const addStops = React.useCallback((foundStops: StopResponse[]) => {
        setStops((currentStops) => mergeStops(currentStops, foundStops));
        setStopsLoadError("");
    }, []);

    React.useEffect(() => {
        let isMounted = true;

        searchStopsCached("", searchStops)
            .then((foundStops) => {
                if (isMounted) {
                    setStops((currentStops) => mergeStops(currentStops, foundStops));
                    setStopsLoadError("");
                }
            })
            .catch((cause: unknown) => {
                if (isMounted) {
                    setStopsLoadError(formatStopError(cause));
                }
            })
            .finally(() => {
                if (isMounted) setIsLoadingStops(false);
            });

        return () => {
            isMounted = false;
        };
    }, []);

    React.useEffect(() => {
        const frame = requestAnimationFrame(() => {
            const initial = initialDateTime ? new Date(initialDateTime) : new Date();
            const date = Number.isNaN(initial.getTime()) ? new Date() : initial;
            setDateTime(date);
            setTimeInput(formatTime(date));
            setCurrentMonth(new Date(date.getFullYear(), date.getMonth(), 1));
        });

        return () => cancelAnimationFrame(frame);
    }, [initialDateTime]);

    const syncDateTime = (next: Date) => {
        setDateTime(next);
        setTimeInput(formatTime(next));
        setCurrentMonth(new Date(next.getFullYear(), next.getMonth(), 1));
    };

    const handleDateSelect = (selected: Date | undefined) => {
        if (!selected || !dateTime) return;
        const updated = new Date(selected);
        updated.setHours(dateTime.getHours(), dateTime.getMinutes(), 0, 0);
        syncDateTime(updated);
    };

    const handleTimeInputChange = (e: React.ChangeEvent<HTMLInputElement>) => {
        const raw = e.target.value.replace(/[^\d:]/g, "");
        if (raw.length <= 5) {
            setTimeInput(raw);
        }
    };

    const commitTimeInput = () => {
        if (!dateTime) return;
        const parsedTime = parseTimeInput(timeInput);
        if (parsedTime) {
            const updated = new Date(dateTime);
            updated.setHours(parsedTime.hours, parsedTime.minutes, 0, 0);
            syncDateTime(updated);
        } else {
            setTimeInput(formatTime(dateTime));
        }
    };

    const shiftDays = (days: number) => {
        if (!dateTime) return;
        syncDateTime(addDays(dateTime, days));
    };

    const handleTimeStep = (direction: 1 | -1) => {
        if (!dateTime) return;
        syncDateTime(shiftQuarter(dateTime, direction));
    };

    const formattedDate = dateTime
        ? dateTime.toLocaleDateString("cs-CZ", { day: "numeric", month: "numeric" })
        : "Dnes";

    const handleSubmit = (event: React.FormEvent<HTMLFormElement>) => {
        event.preventDefault();
        if (!origin || !destination) {
            setSearchError("Vyberte prosím výchozí i cílovou zastávku.");
            return;
        }
        if (origin.id === destination.id) {
            setSearchError("Výchozí a cílová zastávka musí být odlišné.");
            return;
        }

        const selectedDateTime = dateTime ?? new Date();
        const parsedTime = parseTimeInput(timeInput);
        if (!parsedTime && timeInput.trim()) {
            setSearchError("Zadejte prosím platný čas odjezdu.");
            return;
        }

        const departureTime = parsedTime
            ? `${parsedTime.hours.toString().padStart(2, "0")}:${parsedTime.minutes.toString().padStart(2, "0")}`
            : formatTime(selectedDateTime);
        setSearchError("");
        const date = [
            selectedDateTime.getFullYear(),
            (selectedDateTime.getMonth() + 1).toString().padStart(2, "0"),
            selectedDateTime.getDate().toString().padStart(2, "0"),
        ].join("-");
        const params = new URLSearchParams({
            from: origin.id,
            to: destination.id,
            date,
            time: departureTime,
        });
        router.push(`/search?${params.toString()}`);
    };

    return (
        <form onSubmit={handleSubmit} className={compact
            ? "w-full bg-white rounded-2xl flex flex-col gap-3.5"
            : "p-5 w-full max-w-md bg-white rounded-2xl drop-shadow-2xl flex flex-col gap-3.5"}>
            <StopPicker
                value={origin}
                onChange={setOrigin}
                placeholder="Odkud"
                stops={stops}
                loading={isLoadingStops}
                loadError={stopsLoadError}
                onSearch={loadStops}
                onResults={addStops}
                onEmptySelection={() => {
                    if (!origin || !destination) setSearchError("Vyberte prosím výchozí i cílovou zastávku.");
                }}
                onSwap={() => {
                    setOrigin(destination);
                    setDestination(origin);
                }}
            />
            <StopPicker
                value={destination}
                onChange={setDestination}
                placeholder="Kam"
                stops={stops}
                loading={isLoadingStops}
                loadError={stopsLoadError}
                onSearch={loadStops}
                onResults={addStops}
                onEmptySelection={() => {
                    if (!origin || !destination) setSearchError("Vyberte prosím výchozí i cílovou zastávku.");
                }}
            />

            <div className={compact ? "grid grid-cols-[minmax(0,1fr)_minmax(0,1fr)_3rem] gap-2" : "grid grid-cols-2 gap-3"}>
                <div className="flex items-center border border-input rounded-md h-12 bg-background overflow-hidden">
                    <Button
                        type="button"
                        variant="ghost"
                        size="icon"
                        className="h-full w-9 rounded-none shrink-0 text-muted-foreground hover:text-foreground cursor-pointer"
                        onClick={() => shiftDays(-1)}
                        aria-label="Předchozí den"
                    >
                        <CaretLeftIcon className="h-4 w-4" />
                    </Button>

                    <Popover>
                        <PopoverTrigger
                            render={
                                <Button
                                    type="button"
                                    variant="ghost"
                                    className="flex-1 h-full rounded-none px-1 text-base font-medium cursor-pointer"
                                />
                            }
                        >
                            {formattedDate}
                        </PopoverTrigger>
                        <PopoverContent className="p-4 w-auto" align="start">
                            <Calendar
                                mode="single"
                                selected={dateTime}
                                onSelect={handleDateSelect}
                                month={currentMonth}
                                onMonthChange={setCurrentMonth}
                                fixedWeeks
                                className="[--cell-size:--spacing(9.5)] p-0 mb-3"
                                weekStartsOn={1}
                            />
                            <div className="flex gap-2">
                                {[
                                    { label: "Dnes", value: 0 },
                                    { label: "Zítra", value: 1 },
                                ].map((preset) => (
                                    <Button
                                        key={preset.value}
                                        type="button"
                                        variant="outline"
                                        size="sm"
                                        className="flex-1"
                                        onClick={() => {
                                            const now = new Date();
                                            const target = addDays(now, preset.value);
                                            if (dateTime) {
                                                target.setHours(dateTime.getHours(), dateTime.getMinutes(), 0, 0);
                                            }
                                            syncDateTime(target);
                                        }}
                                    >
                                        {preset.label}
                                    </Button>
                                ))}
                            </div>
                        </PopoverContent>
                    </Popover>

                    <Button
                        type="button"
                        variant="ghost"
                        size="icon"
                        className="h-full w-9 rounded-none shrink-0 text-muted-foreground hover:text-foreground cursor-pointer"
                        onClick={() => shiftDays(1)}
                        aria-label="Další den"
                    >
                        <CaretRightIcon className="h-4 w-4" />
                    </Button>
                </div>

                <div className="flex items-center border border-input rounded-md h-12 bg-background overflow-hidden focus-within:ring-1 focus-within:ring-ring">
                    <Button
                        type="button"
                        variant="ghost"
                        size="icon"
                        className="h-full w-9 rounded-none shrink-0 text-muted-foreground hover:text-foreground cursor-pointer"
                        onClick={() => handleTimeStep(-1)}
                        aria-label="Předchozí čtvrthodina"
                    >
                        <CaretLeftIcon className="h-4 w-4" />
                    </Button>

                    <input
                        type="text"
                        inputMode="numeric"
                        value={timeInput}
                        onChange={handleTimeInputChange}
                        onBlur={commitTimeInput}
                        onFocus={(e) => e.target.select()}
                        aria-label="Čas odjezdu"
                        className="flex-1 min-w-0 w-full h-full bg-transparent text-center text-base font-medium tabular-nums outline-none cursor-pointer transition-colors hover:bg-accent hover:text-accent-foreground focus:bg-accent/50"
                    />

                    <Button
                        type="button"
                        variant="ghost"
                        size="icon"
                        className="h-full w-9 rounded-none shrink-0 text-muted-foreground hover:text-foreground cursor-pointer"
                        onClick={() => handleTimeStep(1)}
                        aria-label="Další čtvrthodina"
                    >
                        <CaretRightIcon className="h-4 w-4" />
                    </Button>
                </div>

                {compact && (
                    <Button
                        type="submit"
                        size="icon"
                        className="h-12 w-12 shrink-0 cursor-pointer"
                        aria-label="Hledat spojení"
                    >
                        <MagnifyingGlassIcon className="h-5 w-5" weight="bold" />
                    </Button>
                )}
            </div>

            {searchError && <p role="alert" className={compact ? "text-sm text-destructive sm:col-span-2 lg:col-span-1 xl:col-span-2" : "text-sm text-destructive"}>{searchError}</p>}

            {!compact && <div className="flex gap-3 mt-1">
                <Dialog>
                    <DialogTrigger
                        render={
                            <Button
                                type="button"
                                variant="outline"
                                className="h-12 w-12 p-0 shrink-0 cursor-pointer"
                                aria-label="Možnosti hledání"
                            />
                        }
                    >
                        <SlidersHorizontalIcon className="h-4 w-4" />
                    </DialogTrigger>
                    <DialogContent>
                        <DialogHeader>
                            <DialogTitle>Možnosti hledání</DialogTitle>
                        </DialogHeader>
                        <div className="py-5">
                            <span>Rozšířené možnosti vyhledávání nejsou v současnosti dostupné. Jejich přidání je plánováno v nadcházející verzi.</span>
                        </div>
                        <DialogFooter>
                            <DialogClose render={<Button variant="outline" size="lg"/>}>Rozumím</DialogClose>
                            {/*<Button size="lg">Potvrdit</Button>*/}
                        </DialogFooter>
                    </DialogContent>
                </Dialog>

                <Button type="submit" className="flex-1 h-12 text-base font-semibold cursor-pointer">
                    Hledat spojení
                </Button>
            </div>}
        </form>
    );
}
