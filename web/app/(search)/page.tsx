import SearchForm from "@/components/search-form";
import Map from "@/components/map";
import Logo from "@/components/logo";

export default function Home() {
    return (
        <main className="relative h-dvh flex items-center overflow-hidden">
            <div className="absolute inset-0 z-10 h-full w-full blur-xs">
                <Map interactive={false} zoom={14} showLabels={false} />
                <div className="absolute inset-0 bg-white/50 pointer-events-none z-500" />
            </div>

            <div className="w-full h-full flex flex-col items-center justify-center gap-10 md:gap-15">
                <div className="z-30 text-primary">
                    <Logo width="300"/>
                </div>
                <div className="relative z-50 max-w-7xl mx-auto w-full px-6 sm:px-10 justify-center flex mb-10">
                    <SearchForm />
                </div>
            </div>
        </main>
    );
}