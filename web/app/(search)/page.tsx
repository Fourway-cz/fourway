import SearchForm from "@/components/search-form";
import Map from "@/components/map";
import Logo from "@/components/logo";
import {Card} from "@/components/ui/card";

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
                <div className="relative z-50 max-w-7xl mx-auto w-full px-6 sm:px-10 justify-center mb-10 flex flex-col gap-5 items-center">
                    <SearchForm />
                    <Card className="flex gap-5 p-5 z-10 max-w-md bg-red-50 ring-red-700 text-red-700 text-center">
                        <span>Používáte vývojovou verzi Fourway. Vyhledávání nemusí fungovat správně, ověřujte si správnost údajů!</span>
                    </Card>
                </div>
            </div>
        </main>
    );
}