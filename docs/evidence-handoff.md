# Create, verify, and hand off an evidence package

This walkthrough uses Dossier's bundled synthetic example on Windows. Keep the original input and a verified handoff in separate locations.

## Before you start

Open Dossier and use **Check setup** to confirm that it can find Python 3.11 or later. Use **Pick verifier script** to select the local `bagit.py` verifier. If you are building from source or opening a Windows ZIP that omits the desktop runtime, follow the [README setup instructions](../README.md).

## Run the bundled example

1. Open Help with **F1**, then select **Load example**. To select the example manually, use [the example draft](../examples/spec.json) with [its input CSV](../examples/input.csv) beside it.
2. Choose a new bag folder, then select **Create**. Preserve the expected SHA-256 pin associated with the created package.
3. Select **Review created bag**, then **Verify**. Read the integrity, expected pin, and checklist results separately.
4. Choose a destination for the local handoff and select **Publish**. Select **Review published copy** to check the copy you're preparing to hand off.

## Read the result

- **Integrity** checks the bag's files against its manifests.
- **Expected pin** compares the tag-manifest SHA-256 with the expected value. For a bag from someone else, obtain that value separately from a source you trust.
- **Completeness** checks the evidence requirements. An intact bag can still have missing evidence.
- **Verifier unavailable** means the check could not be performed. It is not proof that the bag passed or failed integrity.

Publishing prepares a local copy. Verification does not establish factual truth, source authenticity, or legal admissibility.
