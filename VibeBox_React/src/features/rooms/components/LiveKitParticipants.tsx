import { useParticipants } from "@livekit/components-react";

export function LiveKitParticipants() {
    const participants = useParticipants();

    return (
        <aside className="livekit-participants">
            <div className="livekit-participants__header">
                <h3>Participants</h3>
                <span>{participants.length}</span>
            </div>

            <div className="livekit-participants__list">
                {participants.map((participant) => {
                    const name = participant.name || participant.identity;
                    const initials = name.slice(0, 2).toUpperCase();

                    return (
                        <div
                            key={participant.identity}
                            className={`livekit-participants__item ${participant.isSpeaking
                                    ? "is-speaking"
                                    : ""
                                }`}
                        >
                            <div className="livekit-participants__avatar">
                                {initials}
                            </div>

                            <div className="livekit-participants__info">
                                <span className="livekit-participants__name">
                                    {name}
                                </span>

                                {participant.isLocal && (
                                    <span className="livekit-participants__you">
                                        You
                                    </span>
                                )}

                                {participant.isSpeaking && (
                                    <span className="livekit-participants__speaking">
                                        Speaking
                                    </span>
                                )}
                            </div>

                            <div className="livekit-participants__devices">
                                <span
                                    className={`livekit-participants__device ${participant.isMicrophoneEnabled
                                            ? "is-enabled"
                                            : "is-disabled"
                                        }`}
                                    title={
                                        participant.isMicrophoneEnabled
                                            ? "Microphone on"
                                            : "Microphone off"
                                    }
                                >
                                    {participant.isMicrophoneEnabled ? "🎤" : "🔇"}
                                </span>

                                <span
                                    className={`livekit-participants__device ${participant.isCameraEnabled
                                            ? "is-enabled"
                                            : "is-disabled"
                                        }`}
                                    title={
                                        participant.isCameraEnabled
                                            ? "Camera on"
                                            : "Camera off"
                                    }
                                >
                                    {participant.isCameraEnabled ? "📷" : "🚫"}
                                </span>
                            </div>
                        </div>
                    );
                })}

                {participants.length === 0 && (
                    <p className="rooms-message">
                        No participants yet.
                    </p>
                )}
            </div>
        </aside>
    );
}
