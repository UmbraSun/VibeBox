import { useMemo, useRef, useState } from "react";
import {
    LiveKitRoom,
    VideoConference,
    type LocalUserChoices,
} from "@livekit/components-react";
import {
    DisconnectReason,
    MediaDeviceFailure,
    type RoomOptions,
} from "livekit-client";
import { LiveKitParticipants } from "@/features/rooms/components/LiveKitParticipants";

export interface LiveKitSessionDetails {
    serverUrl: string;
    participantToken: string;
    choices: LocalUserChoices;
}

interface LiveKitSessionProps {
    session: LiveKitSessionDetails;
    /** Called when the session ends; `error` is null when the user left deliberately. */
    onEnded: (error: string | null) => void;
}

function getDeviceName(kind?: MediaDeviceKind): string {
    switch (kind) {
        case "videoinput":
            return "camera";
        case "audioinput":
            return "microphone";
        default:
            return "camera or microphone";
    }
}

function getMediaDeviceFailureMessage(
    failure?: MediaDeviceFailure,
    kind?: MediaDeviceKind,
): string {
    const device = getDeviceName(kind);

    switch (failure) {
        case MediaDeviceFailure.PermissionDenied:
            return `Access to the ${device} was denied. Allow it in your browser settings.`;
        case MediaDeviceFailure.NotFound:
            return `No ${device} was found.`;
        case MediaDeviceFailure.DeviceInUse:
            return `The ${device} is being used by another application.`;
        default:
            return `Unable to start the ${device}.`;
    }
}

function getDisconnectMessage(reason?: DisconnectReason): string | null {
    switch (reason) {
        case DisconnectReason.CLIENT_INITIATED:
            return null;
        case DisconnectReason.DUPLICATE_IDENTITY:
            return "You joined this call from another tab or device.";
        case DisconnectReason.PARTICIPANT_REMOVED:
            return "You were removed from the call.";
        case DisconnectReason.ROOM_DELETED:
        case DisconnectReason.ROOM_CLOSED:
            return "The call has ended.";
        case DisconnectReason.SERVER_SHUTDOWN:
            return "The call server is restarting. Please rejoin.";
        default:
            return "The connection to the call was lost. Please rejoin.";
    }
}

function isKnownMediaDeviceFailure(error: Error): boolean {
    const failure = MediaDeviceFailure.getFailure(error);

    return failure !== undefined && failure !== MediaDeviceFailure.Other;
}

export function LiveKitSession({ session, onEnded }: LiveKitSessionProps) {
    const [deviceWarning, setDeviceWarning] = useState<string | null>(null);
    const hasConnectedRef = useRef(false);

    const { choices } = session;

    // Capture defaults make later camera/microphone toggles reuse the devices picked in PreJoin.
    const roomOptions = useMemo<RoomOptions>(
        () => ({
            adaptiveStream: true,
            dynacast: true,
            audioCaptureDefaults: {
                deviceId: choices.audioDeviceId || undefined,
            },
            videoCaptureDefaults: {
                deviceId: choices.videoDeviceId || undefined,
            },
        }),
        [choices.audioDeviceId, choices.videoDeviceId],
    );

    return (
        <>
            {deviceWarning && (
                <p className="form-error" role="alert">
                    {deviceWarning}
                </p>
            )}

            <div className="livekit-call">
                <LiveKitRoom
                    data-lk-theme="default"
                    serverUrl={session.serverUrl}
                    token={session.participantToken}
                    options={roomOptions}
                    connect
                    audio={choices.audioEnabled}
                    video={choices.videoEnabled}
                    onConnected={() => {
                        hasConnectedRef.current = true;
                    }}
                    onDisconnected={(reason) => {
                        onEnded(getDisconnectMessage(reason));
                    }}
                    onMediaDeviceFailure={(failure, kind) => {
                        setDeviceWarning(
                            getMediaDeviceFailureMessage(failure, kind),
                        );
                    }}
                    onError={(error) => {
                        // LiveKitRoom also reports failures to publish local tracks here.
                        // Those are already surfaced via onMediaDeviceFailure and must not end the call.
                        if (
                            hasConnectedRef.current ||
                            isKnownMediaDeviceFailure(error)
                        ) {
                            console.warn("LiveKit media error:", error);
                            return;
                        }

                        console.error("LiveKit connection error:", error);
                        onEnded("Unable to connect to the call. Please try again.");
                    }}
                >
                    <div className="livekit-call__content">
                        <div className="livekit-call__conference">
                            <VideoConference />
                        </div>

                        <LiveKitParticipants />
                    </div>
                </LiveKitRoom>
            </div>
        </>
    );
}
