import { Composition } from 'remotion';
import { Explainer, EXPLAINER_FRAMES } from './Explainer';

export const Root = () => (
  <Composition id="Explainer" component={Explainer} durationInFrames={EXPLAINER_FRAMES} fps={30} width={1920} height={1080} />
);
