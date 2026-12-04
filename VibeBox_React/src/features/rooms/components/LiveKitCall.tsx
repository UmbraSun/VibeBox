import { useState } from "react";
import { PreJoin, type LocalUserChoices } from "@livekit/components-react";
import { channelsApi } from "@/api/channelsApi";
import { getErrorMessage } from "@/features/dashboard/utils/getErrorMessage";
import {
    LiveKitSession,
    type LiveKitSessionDetails,
} from "@/features/rooms/components/LiveKitSession";
import "@livekit/components-styles";

interface LiveKitCallProps {
    channelId: string;
}

export function LiveKitCall({ channelId }: LiveKitCallProps) {
    const [session, setSession] = useState<LiveKitSessionDetails | null>(null);
    const [isJoining, setIsJoining] = useState(false);
    const [error, setError] = useState<string | null>(null);

    async function handleJoin(choices: LocalUserChoices) {
        setIsJoining(true);
        setError(null);

        try {
            const result = await channelsApi.getLiveKitToken(channelId);

            if (!result.serverUrl || !result.participantToken) {
                throw new Error(
                    "The server returned incomplete LiveKit connection details.",
                );
            }

            setSession({
                serverUrl: result.serverUrl,
                participantToken: result.participantToken,
                choices,
            });
        } catch (requestError: unknown) {
            setError(
                getErrorMessage(
                    requestError,
                    "Unable to join the video room. Please try again.",
                ),
            );
        } finally {
            setIsJoining(false);
        }
    }

    if (session) {
        return (
            <LiveKitSession
                session={session}
                onEnded={(endError) => {
                    setSession(null);
                    setError(endError);
                }}
            />
        );
    }

    return (
        <div className="livekit-prejoin" data-lk-theme="default">
            <h3>Before joining</h3>
            <p className="rooms-message">
                Check your camera and microphone settings before entering the room.
            </p>

            {error && (
                <p className="form-error" role="alert">
                    {error}
                </p>
            )}

            {isJoining ? (
                <p className="rooms-message">Joining video room...</p>
            ) : (
                <PreJoin
                    // The display name is assigned by the server in the access token.
                    defaults={{ audioEnabled: false, videoEnabled: false }}
                    onValidate={() => true}
                    onError={(previewError) => {
                        console.warn("LiveKit preview error:", previewError);
                        setError(
                            "Unable to preview your camera or microphone. Check browser permissions.",
                        );
                    }}
                    joinLabel="Join call"
                    onSubmit={(choices) => {
                        void handleJoin(choices);
                    }}
                />
            )}
        </div>
    );
}
